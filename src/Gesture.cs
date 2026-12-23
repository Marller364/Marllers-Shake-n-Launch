using System;

namespace MarllersShakeNLaunch;

internal sealed class Gesture
{
    private bool tracking;
    private bool touching;
    private nint screen;
    private long started;
    private int anchor;
    private int extreme;
    private int direction;
    private int reversals;

    public bool Tracking => tracking;

    // Input coordinates and all movement thresholds are physical pixels.
    public bool Sample(int x, int depth, nint monitor, bool allowed, long now, Settings settings)
    {
        bool newTouch = depth == 0 && (!touching || screen != monitor);
        touching = depth == 0;
        if (!allowed || depth < 0 || depth >= settings.EdgeDepth || screen != monitor)
            tracking = false;
        screen = monitor;
        if (!allowed || depth < 0 || depth >= settings.EdgeDepth)
            return false;

        if (!tracking)
        {
            if (!newTouch)
                return false;
            tracking = true;
            started = now;
            extreme = anchor = x;
            direction = reversals = 0;
            return false;
        }
        if (now - started > settings.GestureTime)
        {
            tracking = false;
            return false;
        }
        if (direction == 0)
        {
            if (Math.Abs(x - anchor) >= settings.Travel)
            {
                direction = Math.Sign(x - anchor);
                extreme = x;
            }
            return false;
        }
        int movement = (x - extreme) * direction;
        if (movement > 0)
            extreme = x;
        if (movement > -settings.Travel)
            return false;

        direction = -direction;
        extreme = x;
        if (++reversals < settings.Reversals)
            return false;
        tracking = false;
        return true;
    }

    public void Reset() => tracking = touching = false;
}

internal sealed class LeaveTimer
{
    private long? leftAt;
    public bool Update(bool inside, bool held, long now, int delay)
    {
        if (inside || held)
        {
            leftAt = null;
            return false;
        }
        leftAt ??= now;
        return now - leftAt.Value >= delay;
    }
    public void Reset() => leftAt = null;
}
