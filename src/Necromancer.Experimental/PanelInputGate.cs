namespace Necromancer.Experimental;

// UI input is still read by Unity; only the offline Quantum command is suppressed.
internal sealed class PanelInputGate
{
    private bool _waitingForRelease;
    private long _resumeAt;
    internal bool Observe(bool active, bool pointerHeld, long now)
    {
        if (active) { _waitingForRelease = true; _resumeAt = now + 150; return true; }
        if (_waitingForRelease)
        {
            if (pointerHeld) { _resumeAt = now + 150; return true; }
            _waitingForRelease = false;
            _resumeAt = now + 150;
        }
        return now < _resumeAt;
    }
}
