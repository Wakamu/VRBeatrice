namespace VRBeatrice.Core.Ui;

internal sealed class UiHitRegion
{
    private readonly Func<Point, bool>? _contains;

    public UiHitRegion(string id, Rectangle bounds, Action action, Func<Point, bool>? contains = null)
    {
        Id = id;
        Bounds = bounds;
        Action = action;
        _contains = contains;
    }

    public UiHitRegion(string id, Rectangle bounds, Action<Point> pointAction, Func<Point, bool>? contains = null)
    {
        Id = id;
        Bounds = bounds;
        PointAction = pointAction;
        _contains = contains;
    }

    public string Id { get; }
    public Rectangle Bounds { get; }
    public Action? Action { get; }
    public Action<Point>? PointAction { get; }

    public void Invoke(Point point)
    {
        if (PointAction is not null)
            PointAction(point);
        else
            Action?.Invoke();
    }

    public bool Contains(Point point)
    {
        if (!Bounds.Contains(point))
            return false;

        return _contains is null || _contains(point);
    }
}
