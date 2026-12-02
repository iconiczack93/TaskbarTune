using Windows.Media.Control;
using Windows.Storage.Streams;

namespace SpotifyTaskbarWidget;

public sealed record TrackInfo(string Title, string Artist, bool IsPlaying, bool? IsShuffle,
    TimeSpan Position, TimeSpan Duration, DateTime PositionAtUtc);

/// <summary>
/// Lê a música atual através da API de media do Windows (SMTC).
/// O Spotify desktop publica aqui a faixa em reprodução — não é preciso
/// login nem API do Spotify. Prefere a sessão do Spotify; se não existir,
/// usa a sessão de media ativa.
/// </summary>
public sealed class MediaService
{
    private GlobalSystemMediaTransportControlsSessionManager? _manager;
    private GlobalSystemMediaTransportControlsSession? _session;
    private readonly SemaphoreSlim _reconnectGate = new(1, 1);
    private DateTime _lastSessionCheckUtc = DateTime.MinValue;
    private DateTime _lastManagerRequestUtc = DateTime.MinValue;
    private bool _managerNeedsReconnect;
    private bool _stopped;

    /// <summary>Disparado (em thread de background) quando a faixa ou o estado mudam.</summary>
    public event Action? Changed;

    /// <summary>Disparado só quando a posição/duração mudam — acontece a cada poucos
    /// segundos, por isso o tratamento tem de ser leve.</summary>
    public event Action? TimelineChanged;

    public async Task InitializeAsync()
    {
        // No arranque com o Windows o WinRT pode ainda não estar pronto — uma
        // falha transitória aqui deixava o widget sem faixa a sessão INTEIRA.
        // Insistir com recuo (4s→64s, ~2 min) antes de desistir de vez.
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                var manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync()
                    .AsTask().WaitAsync(TimeSpan.FromSeconds(5));
                AttachManager(manager);
                break;
            }
            catch (Exception ex)
            {
                if (attempt >= 5)
                {
                    // Sem a API de sessões de media (edições N sem Media Feature
                    // Pack, WinRT avariado) — deixar rasto para o report
                    Diag.Once("smtc-init", "Media session API unavailable (this is why nothing shows as playing): " + ex.Message);
                    return;
                }
                await Task.Delay(TimeSpan.FromSeconds(4 << attempt));
            }
        }
        PickSession();
    }

    private void AttachManager(GlobalSystemMediaTransportControlsSessionManager manager)
    {
        lock (_pickLock)
        {
            if (_stopped) return;
            if (_manager != null)
            {
                try { _manager.SessionsChanged -= OnSessionsChanged; } catch { }
            }
            _manager = manager;
            _manager.SessionsChanged += OnSessionsChanged;
            _lastManagerRequestUtc = DateTime.UtcNow;
            _managerNeedsReconnect = false;
        }
    }

    private void OnSessionsChanged(GlobalSystemMediaTransportControlsSessionManager sender,
        SessionsChangedEventArgs args) => PickSession();

    // SessionsChanged can be missed after Spotify restarts or Windows resumes.
    // Poll the existing manager first, then replace a disconnected manager with
    // a bounded request. Never require a restart of the widget to recover.
    private async Task RefreshSessionAsync()
    {
        if (_stopped) return;
        if (!_managerNeedsReconnect &&
            (_session == null || DateTime.UtcNow - _lastSessionCheckUtc >= TimeSpan.FromSeconds(3)))
            PickSession(notify: false);
        if ((_session != null && !_managerNeedsReconnect) ||
            DateTime.UtcNow - _lastManagerRequestUtc < TimeSpan.FromSeconds(15) ||
            !await _reconnectGate.WaitAsync(0))
            return;
        try
        {
            if (_stopped) return;
            _lastManagerRequestUtc = DateTime.UtcNow;
            var manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync()
                .AsTask().WaitAsync(TimeSpan.FromSeconds(3));
            AttachManager(manager);
            PickSession(notify: false);
        }
        catch (Exception ex)
        {
            Diag.Once("smtc-reconnect", "Reconnecting the Windows media session failed: " + ex.GetType().Name);
        }
        finally { _reconnectGate.Release(); }
    }

    private readonly object _pickLock = new();

    /// <summary>Dessubscreve tudo — sem isto, uma janela fechada ficava presa
    /// na memória pelos eventos WinRT e continuava a processar sessões.</summary>
    public void Shutdown()
    {
        lock (_pickLock)
        {
            _stopped = true;
            if (_manager != null)
            {
                try { _manager.SessionsChanged -= OnSessionsChanged; } catch { }
                _manager = null;
            }
            var old = _session;
            _session = null;
            if (old != null)
            {
                try
                {
                    old.MediaPropertiesChanged -= OnMediaPropertiesChanged;
                    old.PlaybackInfoChanged -= OnPlaybackInfoChanged;
                    old.TimelinePropertiesChanged -= OnTimelineChanged;
                }
                catch { }
            }
        }
    }

    private void PickSession(bool notify = true)
    {
        var manager = _manager;
        if (_stopped || manager == null) return;
        _lastSessionCheckUtc = DateTime.UtcNow;

        // Apenas sessões do Spotify — sem fallback para outras apps (Chrome, etc.),
        // senão o widget mostra media de outros programas quando o Spotify fecha.
        GlobalSystemMediaTransportControlsSession? chosen = null;
        try
        {
            var sessions = manager.GetSessions();
            chosen = sessions.FirstOrDefault(s =>
                (s.SourceAppUserModelId ?? "").Contains("spotify", StringComparison.OrdinalIgnoreCase));
            // Há sessões mas nenhuma é do Spotify: só é anómalo se o Spotify
            // estiver mesmo a correr (Chrome/YouTube com o Spotify fechado é o
            // dia-a-dia normal — registá-lo enchia o log de falsos erros)
            if (chosen == null && sessions.Count > 0)
            {
                var procs = System.Diagnostics.Process.GetProcessesByName("Spotify");
                bool spotifyRunning = procs.Length > 0;
                foreach (var p in procs) p.Dispose();
                if (spotifyRunning)
                    Diag.Once("no-spotify-session",
                        "Media sessions present but none matches Spotify: " +
                        string.Join(", ", sessions.Select(x => x.SourceAppUserModelId ?? "(null)")));
            }
        }
        catch (Exception ex)
        {
            Diag.Once("get-sessions", "Reading media sessions failed: " + ex.Message);
        }

        // SessionsChanged chega em threads WinRT em rajadas (arranque/fecho do
        // Spotify): sem lock, duas trocas entrelaçadas duplicavam subscrições
        // ou deixavam handlers presos numa sessão morta
        lock (_pickLock)
        {
            if (_stopped) return;
            var old = _session;
            if (ReferenceEquals(old, chosen))
            {
                if (chosen == null && notify) Changed?.Invoke();
                return;
            }
            if (old != null)
            {
                try
                {
                    old.MediaPropertiesChanged -= OnMediaPropertiesChanged;
                    old.PlaybackInfoChanged -= OnPlaybackInfoChanged;
                    old.TimelinePropertiesChanged -= OnTimelineChanged;
                }
                catch { }
            }

            _session = chosen;
            if (chosen != null)
            {
                chosen.MediaPropertiesChanged += OnMediaPropertiesChanged;
                chosen.PlaybackInfoChanged += OnPlaybackInfoChanged;
                chosen.TimelinePropertiesChanged += OnTimelineChanged;
            }
        }

        if (notify) Changed?.Invoke();
    }

    private void OnMediaPropertiesChanged(GlobalSystemMediaTransportControlsSession sender, MediaPropertiesChangedEventArgs args) =>
        Changed?.Invoke();

    private void OnPlaybackInfoChanged(GlobalSystemMediaTransportControlsSession sender, PlaybackInfoChangedEventArgs args) =>
        Changed?.Invoke();

    private void OnTimelineChanged(GlobalSystemMediaTransportControlsSession sender, TimelinePropertiesChangedEventArgs args) =>
        TimelineChanged?.Invoke();

    /// <summary>Leitura rápida da timeline (sem propriedades da faixa nem capa).</summary>
    public (TimeSpan Position, TimeSpan Duration, bool IsPlaying, DateTime PositionAtUtc)? GetTimeline()
    {
        var s = _session;
        if (s == null) return null;
        try
        {
            var tl = s.GetTimelineProperties();
            var pi = s.GetPlaybackInfo();
            return (tl?.Position ?? TimeSpan.Zero,
                    tl != null ? tl.EndTime - tl.StartTime : TimeSpan.Zero,
                    pi?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing,
                    tl?.LastUpdatedTime.UtcDateTime ?? DateTime.UtcNow);
        }
        catch
        {
            return null;
        }
    }

    public async Task<TrackInfo?> GetTrackAsync()
    {
        await RefreshSessionAsync();
        var s = _session;
        if (s == null) return null;
        try
        {
            var props = await s.TryGetMediaPropertiesAsync()
                .AsTask().WaitAsync(TimeSpan.FromSeconds(3));
            var pi = s.GetPlaybackInfo();
            bool playing = pi?.PlaybackStatus ==
                           GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;

            var tl = s.GetTimelineProperties();
            TimeSpan position = tl?.Position ?? TimeSpan.Zero;
            TimeSpan duration = tl != null ? tl.EndTime - tl.StartTime : TimeSpan.Zero;
            DateTime positionAt = tl?.LastUpdatedTime.UtcDateTime ?? DateTime.UtcNow;

            return new TrackInfo(props?.Title ?? "", props?.Artist ?? "", playing, pi?.IsShuffleActive,
                position, duration, positionAt);
        }
        catch (Exception ex)
        {
            Diag.Once("get-track", "Reading track from the Spotify session failed: " + ex.GetType().Name);
            lock (_pickLock)
            {
                if (ReferenceEquals(_session, s))
                {
                    try
                    {
                        s.MediaPropertiesChanged -= OnMediaPropertiesChanged;
                        s.PlaybackInfoChanged -= OnPlaybackInfoChanged;
                        s.TimelinePropertiesChanged -= OnTimelineChanged;
                    }
                    catch { }
                    _session = null;
                    // The next refresh requests a new manager instead of
                    // repeatedly reading the same disconnected session object.
                    _managerNeedsReconnect = true;
                }
            }
            return null;
        }
    }

    public async Task<byte[]?> GetThumbnailAsync()
    {
        var s = _session;
        if (s == null) return null;
        try
        {
            var props = await s.TryGetMediaPropertiesAsync();
            if (props?.Thumbnail == null) return null;

            using var stream = await props.Thumbnail.OpenReadAsync();
            if (stream.Size == 0) return null;

            var bytes = new byte[stream.Size];
            using var reader = new DataReader(stream.GetInputStreamAt(0));
            await reader.LoadAsync((uint)stream.Size);
            reader.ReadBytes(bytes);
            return bytes;
        }
        catch
        {
            return null;
        }
    }

    public async Task TogglePlayPauseAsync()
    {
        var s = _session;
        if (s == null) return;
        try { await s.TryTogglePlayPauseAsync(); } catch { }
    }

    public async Task NextAsync()
    {
        var s = _session;
        if (s == null) return;
        try { await s.TrySkipNextAsync(); } catch { }
    }

    public async Task PreviousAsync()
    {
        var s = _session;
        if (s == null) return;
        try { await s.TrySkipPreviousAsync(); } catch { }
    }

    public async Task SeekAsync(TimeSpan position)
    {
        var s = _session;
        if (s == null) return;
        try { await s.TryChangePlaybackPositionAsync(position.Ticks); } catch { }
    }

    public async Task CycleRepeatAsync()
    {
        var s = _session;
        if (s == null) return;
        try
        {
            var current = s.GetPlaybackInfo()?.AutoRepeatMode ?? Windows.Media.MediaPlaybackAutoRepeatMode.None;
            var next = current switch
            {
                Windows.Media.MediaPlaybackAutoRepeatMode.None => Windows.Media.MediaPlaybackAutoRepeatMode.List,
                Windows.Media.MediaPlaybackAutoRepeatMode.List => Windows.Media.MediaPlaybackAutoRepeatMode.Track,
                _ => Windows.Media.MediaPlaybackAutoRepeatMode.None,
            };
            await s.TryChangeAutoRepeatModeAsync(next);
        }
        catch { }
    }

    public async Task ToggleShuffleAsync()
    {
        var s = _session;
        if (s == null) return;
        try
        {
            bool current = s.GetPlaybackInfo()?.IsShuffleActive ?? false;
            await s.TryChangeShuffleActiveAsync(!current);
        }
        catch { }
    }
}
