using Avalonia;

namespace Styria.App;

/// <summary>This record describes a guide to draw between two ends.</summary>
/// <param name="Upright">True for a guide at an x; false for one at a y.</param>
/// <param name="At">The x or y of the guide.</param>
/// <param name="From">Where it starts.</param>
/// <param name="To">Where it ends.</param>
/// <remarks>It is upright at an x, or else level at a y.</remarks>
public sealed record Guide(bool Upright, double At, double From, double To);

/// <summary>This class finds what a box being moved or resized lines up with, when it comes close.</summary>
public static class Snapping
{
    /// <summary>This constant is how near an edge has to come to be taken the rest of the way.</summary>
    public const double Reach = 5;

    /// <summary>This constant is the space left between a control and what is next to it or around it.</summary>
    public const double Gap = 8;

    /// <summary>This method moves a box to line up with the controls near it.</summary>
    /// <param name="box">Where the box is before snapping.</param>
    /// <param name="across">
    /// Which parts may move sideways: -1 the left edge, 1 the right, null all of it, 0 none.
    /// </param>
    /// <param name="down">The same for up and down.</param>
    /// <param name="neighbours">The other controls in the same panel.</param>
    /// <param name="containers">What the box is in: its panel, and its cell of a grid.</param>
    /// <returns>How much further to go, and the guides that show why.</returns>
    public static (Vector By, IReadOnlyList<Guide> Guides) Snap(Rect box, int? across, int? down,
        IReadOnlyList<Rect> neighbours, IReadOnlyList<Rect> containers)
    {
        var sideways = Along(box, across, neighbours, containers);
        // The same sums, with the picture turned on its side.
        var upright = Along(Turn(box), down, neighbours.Select(Turn).ToList(), containers.Select(Turn).ToList());
        var by = new Vector(sideways.By, upright.By);
        var moved = new Rect(
            box.X + (across == 1 ? 0 : by.X), box.Y + (down == 1 ? 0 : by.Y),
            box.Width + (across == 1 ? by.X : across == -1 ? -by.X : 0),
            box.Height + (down == 1 ? by.Y : down == -1 ? -by.Y : 0));

        var guides = new List<Guide>();
        guides.AddRange(sideways.Found.Select(f => new Guide(true, f.At,
            Math.Min(moved.Top, f.Other.Top), Math.Max(moved.Bottom, f.Other.Bottom))));
        // Turned back, an end that was top and bottom is left and right.
        guides.AddRange(upright.Found.Select(f => new Guide(false, f.At,
            Math.Min(moved.Left, f.Other.Top), Math.Max(moved.Right, f.Other.Bottom))));
        return (by, guides.Distinct().ToList());
    }

    private static Rect Turn(Rect r) => new(r.Y, r.X, r.Height, r.Width);

    private static (double By, List<(double At, Rect Other)> Found) Along(
        Rect box, int? moving, IReadOnlyList<Rect> neighbours, IReadOnlyList<Rect> containers)
    {
        if (moving == 0)
            return (0, []);
        var (near, far, middle) = (moving is null or -1, moving is null or 1, moving is null);
        var choices = new List<(double By, double At, Rect Other)>();

        void Offer(bool may, double edge, double target, Rect other)
        {
            if (may && Math.Abs(target - edge) <= Reach)
                choices.Add((target - edge, target, other));
        }

        foreach (var other in neighbours)
        {
            Offer(near, box.Left, other.Left, other);
            Offer(far, box.Right, other.Right, other);
            Offer(middle, box.Center.X, other.Center.X, other);
            // Spacing only means something between controls that are side by side.
            if (box.Top < other.Bottom && other.Top < box.Bottom)
            {
                Offer(near, box.Left, other.Right + Gap, other);
                Offer(far, box.Right, other.Left - Gap, other);
            }
        }

        foreach (var holder in containers)
        {
            Offer(near, box.Left, holder.Left, holder);
            Offer(near, box.Left, holder.Left + Gap, holder);
            Offer(far, box.Right, holder.Right, holder);
            Offer(far, box.Right, holder.Right - Gap, holder);
            Offer(middle, box.Center.X, holder.Center.X, holder);
        }

        if (choices.Count == 0)
            return (0, []);
        var best = choices.MinBy(c => Math.Abs(c.By)).By;
        return (best, choices.Where(c => Math.Abs(c.By - best) < 0.5).Select(c => (c.At, c.Other)).ToList());
    }
}
