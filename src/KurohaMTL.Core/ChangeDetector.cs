namespace KurohaMTL;

/// <summary>A small greyscale copy of a captured frame, used for cheap comparisons.</summary>
public sealed record Thumbnail(int Width, int Height, byte[] Pixels)
{
    private const int VisibleDelta = 40;

    /// <summary>
    /// Percentage of pixels (0-100) that visibly changed. Counting pixels rather than
    /// averaging brightness means a short line in a large box still registers.
    /// </summary>
    public double DifferenceFrom(Thumbnail other)
    {
        if (Width != other.Width || Height != other.Height)
            return 100;
        int changed = 0;
        for (int i = 0; i < Pixels.Length; i++)
            if (Math.Abs(Pixels[i] - other.Pixels[i]) > VisibleDelta)
                changed++;
        return Pixels.Length == 0 ? 0 : 100.0 * changed / Pixels.Length;
    }
}

/// <summary>
/// Decides when a new, settled line of text is on screen: the frame must differ from the
/// last translated one and have stayed still for <c>stableFrames</c> polls, so typewriter
/// text is translated once it has finished, not on every character.
/// </summary>
public sealed class ChangeDetector(double threshold = 0.5, int stableFrames = 2)
{
    private Thumbnail? _lastDone;
    private Thumbnail? _prev;
    private int _still;

    public bool Feed(Thumbnail frame)
    {
        _still = _prev is not null && frame.DifferenceFrom(_prev) < threshold ? _still + 1 : 0;
        _prev = frame;

        if (_still < stableFrames)
            return false;
        if (_lastDone is not null && frame.DifferenceFrom(_lastDone) < threshold)
            return false;
        _lastDone = frame;
        return true;
    }

    /// <summary>Record a frame translated by hand so auto mode doesn't repeat it.</summary>
    public void MarkDone(Thumbnail frame) => _lastDone = frame;

    public void Reset()
    {
        _lastDone = null;
        _prev = null;
        _still = 0;
    }
}
