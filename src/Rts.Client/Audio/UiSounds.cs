namespace Rts.Client.Audio;

/// <summary>
/// Fire-and-forget UI sound requests from widgets and input code (main thread). <see cref="GameAudio"/> drains
/// them once per frame; without audio they are simply discarded.
/// </summary>
public static class UiSounds
{
    private static int _click, _confirm, _error;

    /// <summary>A button was pressed.</summary>
    public static void Click() => _click++;

    /// <summary>An order was issued (acknowledgement blip).</summary>
    public static void Confirm() => _confirm++;

    /// <summary>An action was rejected (invalid placement, no valid target...).</summary>
    public static void Error() => _error++;

    private static readonly List<SoundId> _extra = new();
    /// <summary>(I9) A chat line arrived (multiplayer).</summary>
    public static void Chat() => Extra(SoundId.UiChat);
    /// <summary>(I9) A player or observer joined.</summary>
    public static void Joined() => Extra(SoundId.UiPlayerJoined);
    /// <summary>(I9) A player or observer left or dropped.</summary>
    public static void Left() => Extra(SoundId.UiPlayerLeft);
    private static void Extra(SoundId id) { if (!_extra.Contains(id)) _extra.Add(id); }
    /// <summary>(I9) The dedicated interface sounds queued since the last drain (each at most once per frame).</summary>
    public static SoundId[] DrainExtra()
    {
        if (_extra.Count == 0) return [];
        var r = _extra.ToArray();
        _extra.Clear();
        return r;
    }

    public static (int click, int confirm, int error) Drain()
    {
        var r = (_click, _confirm, _error);
        _click = _confirm = _error = 0;
        return r;
    }
}
