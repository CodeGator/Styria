using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Styria.App;

/// <summary>This control draws the splash screen at a given time: a sellsword takes a purse and bows.</summary>
internal sealed class SplashView : Control
{
    private const string Heading = "STYRIA";
    private const string Tagline = "AVALONIA XAML DESIGNER";
    private const string Quip = "Loyal until a better offer.";

    private const double Ground = 322;
    private const double TPurse = 0.9, TCatch = 1.45, TRise = 2.35, TBow = 2.95, THit = 3.3, TSmash = 3.8;

    /// <summary>This is how long the whole splash lasts, in seconds.</summary>
    public const double Length = 7.6;

    /// <summary>This property is the time shown, in seconds from the start.</summary>
    public double Time { get; set; }

    private static Color C(uint rgb, double a = 1) =>
        Color.FromArgb((byte)(Math.Clamp(a, 0, 1) * 255), (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);

    private static IBrush B(uint rgb, double a = 1) => new SolidColorBrush(C(rgb, a));

    private static Pen P(uint rgb, double width, double a = 1) =>
        new(B(rgb, a), width, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);

    private static double Smooth(double x)
    {
        x = Math.Clamp(x, 0, 1);
        return x * x * (3 - (2 * x));
    }

    private static double Lerp(double a, double b, double f) => a + ((b - a) * f);

    private static Point Lerp(Point a, Point b, double f) => new(Lerp(a.X, b.X, f), Lerp(a.Y, b.Y, f));

    private static double Hash(int i)
    {
        var x = Math.Sin((i * 127.1) + 311.7) * 43758.5453;
        return x - Math.Floor(x);
    }

    private static void Poly(DrawingContext c, IBrush? fill, IPen? pen, params Point[] points)
    {
        var g = new StreamGeometry();
        using (var s = g.Open())
        {
            s.BeginFigure(points[0], fill is not null);
            foreach (var p in points[1..]) s.LineTo(p);
            s.EndFigure(fill is not null);
        }
        c.DrawGeometry(fill, pen, g);
    }

    private static void Curve(DrawingContext c, IPen pen, Point from, Point control, Point to)
    {
        var g = new StreamGeometry();
        using (var s = g.Open())
        {
            s.BeginFigure(from, false);
            s.QuadraticBezierTo(control, to);
            s.EndFigure(false);
        }
        c.DrawGeometry(null, pen, g);
    }

    /// <summary>The middle joint of a limb of two fixed lengths, so that it never stretches.</summary>
    private static Point Joint(Point root, ref Point end, double first, double second, double side)
    {
        var d = end - root;
        var length = Math.Max(0.001, Math.Sqrt((d.X * d.X) + (d.Y * d.Y)));
        var dir = d / length;
        var reach = Math.Clamp(length, Math.Abs(first - second) + 0.5, first + second - 0.5);
        end = root + (dir * reach);
        var a = ((first * first) - (second * second) + (reach * reach)) / (2 * reach);
        var h = Math.Sqrt(Math.Max(0, (first * first) - (a * a)));
        return root + (dir * a) + (new Vector(-dir.Y, dir.X) * h * side);
    }

    /// <inheritdoc/>
    public override void Render(DrawingContext c)
    {
        var t = Time;
        Scene(c, t);
        Urn(c, t);
        Barrel(c);
        Captain(c, t);
        Title(c, t);
    }

    private static void Scene(DrawingContext c, double t)
    {
        var sky = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(C(0x3B3A6E), 0), new GradientStop(C(0xB0607A), 0.45),
                new GradientStop(C(0xF29A55), 0.75), new GradientStop(C(0xFFD27A), 1),
            },
        };
        c.DrawRectangle(sky, null, new Rect(0, 0, 640, 252));
        var sun = new Point(246, 214);
        for (var i = 3; i > 0; i--) c.DrawEllipse(B(0xFFE3A0, 0.10), null, sun, 30 + (i * 17), 30 + (i * 17));
        c.DrawEllipse(B(0xFFF0C0), null, sun, 31, 31);
        foreach (var (x, y, w) in new[] { (70.0, 62.0, 90.0), (250.0, 38.0, 70.0), (560.0, 34.0, 80.0), (190.0, 128.0, 54.0) })
        {
            var drift = x + (t * 3);
            c.DrawEllipse(B(0xF7B9A0, 0.35), null, new Point(drift, y), w * 0.6, 6);
            c.DrawEllipse(B(0xF7B9A0, 0.28), null, new Point(drift + 24, y - 5), w * 0.35, 6);
        }

        // Far islands, then the sea.
        Poly(c, B(0x8A5578), null, new(0, 226), new(60, 206), new(130, 222), new(190, 228), new(0, 228));
        Poly(c, B(0x8A5578), null, new(330, 228), new(420, 214), new(520, 220), new(640, 198), new(640, 228));
        c.DrawRectangle(B(0x4E5C86), null, new Rect(0, 226, 640, 40));
        for (var i = 0; i < 46; i++)
        {
            var near = Math.Abs((Hash(i) * 640) - 246) < 60;
            var x = near ? 214 + (Hash(i + 90) * 64) : Hash(i) * 640;
            var y = 229 + (Hash(i + 7) * 30);
            var a = 0.25 + (0.45 * (0.5 + (0.5 * Math.Sin((t * 2.4) + i))));
            c.DrawLine(P(near ? 0xFFE9A8u : 0xF4B08Au, 1.4, a), new(x, y), new(x + 9, y));
        }

        // The city on the right: domes, a bell tower, tiled roofs.
        var walls = new uint[] { 0xD9A06C, 0xC9805C, 0xE2B583, 0xB86F58 };
        c.DrawRectangle(B(0xC98D68), null, new Rect(584, 150, 24, 110));
        Poly(c, B(0x8E3F35), null, new(580, 151), new(596, 126), new(612, 151));
        c.DrawRectangle(B(0x5A2E3C), null, new Rect(591, 162, 10, 16), 5, 5);
        c.DrawEllipse(B(0x4F8C86), null, new Point(486, 232), 27, 24);
        c.DrawLine(P(0xE8C66A, 2), new(486, 208), new(486, 198));
        for (var i = 0; i < 11; i++)
        {
            var x = 318 + (i * 31.0);
            var top = 232 + (Hash(i + 3) * 18);
            c.DrawRectangle(B(walls[i % 4]), null, new Rect(x, top, 30, 300 - top));
            Poly(c, B(i % 2 == 0 ? 0xA8483Au : 0x93402Fu), null, new(x - 3, top), new(x + 15, top - 13), new(x + 33, top));
            for (var w = 0; w < 2; w++)
                c.DrawRectangle(B(Hash((i * 5) + w) > 0.5 ? 0xFFD887u : 0x5A2E3Cu), null, new Rect(x + 6 + (w * 13), top + 9, 5, 9), 2, 2);
        }
        foreach (var (x, h) in new[] { (322.0, 66.0), (339.0, 48.0), (628.0, 84.0) })
        {
            c.DrawEllipse(B(0x2F4A3E), null, new Point(x, 278 - (h / 2)), 7.5, h / 2);
        }

        // The quay, with a stone rail.
        c.DrawRectangle(B(0x8C6F6A), null, new Rect(0, 282, 640, 98));
        c.DrawRectangle(B(0xD8C1A0), null, new Rect(0, 258, 640, 7));
        for (var x = 8.0; x < 640; x += 24)
            c.DrawEllipse(B(0xBFA287), null, new Point(x, 274), 4.5, 10);
        c.DrawRectangle(B(0xC7AD8F), null, new Rect(0, 282, 640, 6));
        for (var row = 0; row < 4; row++)
        {
            var y = 306 + (row * 22);
            c.DrawLine(P(0x5E4650, 1, 0.55), new(0, y), new(640, y));
            for (var x = (row % 2) * 40.0; x < 640; x += 82)
                c.DrawLine(P(0x5E4650, 1, 0.55), new(x, y), new(x - (8 + (row * 3)), y + 22));
        }

        // A banner stirring on its pole.
        c.DrawLine(P(0x4A2C30, 3), new(16, 70), new(16, 260));
        var sway = Math.Sin(t * 2.2) * 4;
        Poly(c, B(0x9E2F3C), P(0xE8C66A, 1.5), new(18, 76), new(52 + sway, 82), new(50 - sway, 150), new(34, 138), new(18, 148));
        c.DrawEllipse(B(0xE8C66A), null, new Point(34 + (sway * 0.4), 106), 8, 8);
    }

    /// <summary>The urn on its column, which the scabbard knocks off.</summary>
    private static void Urn(DrawingContext c, double t)
    {
        c.DrawRectangle(B(0xD8C1A0), null, new Rect(90, 250, 36, 7));
        c.DrawRectangle(B(0xBFA287), null, new Rect(96, 257, 24, 60));
        c.DrawRectangle(B(0xD8C1A0), null, new Rect(90, 315, 36, 8));
        foreach (var x in new[] { 102.0, 108.0, 114.0 }) c.DrawLine(P(0x8C6F6A, 1.2), new(x, 262), new(x, 310));

        if (t < TSmash)
        {
            var f = Math.Clamp((t - THit) / (TSmash - THit), 0, 1);
            var at = new Point(108 - (44 * f), 232 + (80 * f * f));
            using (c.PushTransform(Matrix.CreateRotation(-2.1 * f) * Matrix.CreateTranslation(at.X, at.Y)))
            {
                c.DrawEllipse(B(0x3F7C8C), null, new Point(0, 2), 14, 15);
                c.DrawRectangle(B(0x3F7C8C), null, new Rect(-6, -20, 12, 10));
                c.DrawRectangle(B(0xE8C66A), null, new Rect(-9, -22, 18, 4), 2, 2);
                c.DrawRectangle(B(0xE8C66A), null, new Rect(-8, 15, 16, 4), 2, 2);
                c.DrawLine(P(0xE8C66A, 2), new(-13, 0), new(13, 0));
            }
            return;
        }
        var spread = Smooth((t - TSmash) / 0.35);
        for (var i = 0; i < 9; i++)
        {
            var x = 66 + ((i - 4) * 9 * spread);
            var y = 320 + (Hash(i) * 10) - (Math.Sin(Math.PI * spread) * 22 * Hash(i + 4));
            Poly(c, B(i % 3 == 0 ? 0xE8C66Au : 0x3F7C8Cu), null, new(x - 5, y), new(x + 1, y - 6 - (Hash(i + 2) * 4)), new(x + 6, y + 1));
        }
        if (t < TSmash + 0.5)
        {
            var a = 1 - ((t - TSmash) / 0.5);
            for (var i = 0; i < 6; i++)
            {
                var v = new Vector(Math.Cos(Math.PI + (i * 0.63)), Math.Sin(Math.PI + (i * 0.63)));
                c.DrawLine(P(0xFFF4D0, 2, a), new Point(66, 314) + (v * 16), new Point(66, 314) + (v * 28));
            }
        }
    }

    private static void Barrel(DrawingContext c)
    {
        var g = new StreamGeometry();
        using (var s = g.Open())
        {
            s.BeginFigure(new(116, 270), true);
            s.LineTo(new(164, 270));
            s.QuadraticBezierTo(new(176, 296), new(164, 322));
            s.LineTo(new(116, 322));
            s.QuadraticBezierTo(new(104, 296), new(116, 270));
            s.EndFigure(true);
        }
        c.DrawGeometry(B(0x7A4A2E), null, g);
        foreach (var x in new[] { 128.0, 140.0, 152.0 }) c.DrawLine(P(0x57321F, 1.4), new(x, 271), new(x, 321));
        foreach (var y in new[] { 278.0, 312.0 }) c.DrawLine(P(0x3B3436, 4), new(112, y), new(168, y));
        c.DrawEllipse(B(0x93603C), null, new Point(140, 270), 24, 4.5);

        // A bottle he has finished with.
        c.DrawRectangle(B(0x2F6A4A), null, new Rect(300, 326, 24, 11), 5, 5);
        c.DrawRectangle(B(0x2F6A4A), null, new Rect(322, 329, 11, 5), 2, 2);
    }

    private static void Captain(DrawingContext c, double t)
    {
        var rise = Smooth((t - TRise) / 0.45);
        var bow = Smooth((t - TBow) / 0.45);
        var caught = Smooth((t - TPurse) / (TCatch - TPurse));
        var perk = Smooth((t - TCatch - 0.15) / 0.4);
        var hop = Math.Sin(Math.PI * Math.Clamp((t - TRise) / 0.45, 0, 1)) * 12;

        var hip = Lerp(Lerp(new Point(140, 262), new Point(206, 248), rise), new Point(196, 252), bow) - new Vector(0, hop);
        var lean = Lerp(Lerp(Lerp(-0.36, -0.12, perk), 0.04, rise), 1.12, bow);
        var up = new Vector(Math.Sin(lean), -Math.Cos(lean));
        var front = new Vector(-up.Y, up.X);
        var shoulder = hip + (up * 50);
        var head = hip + (up * 71) + new Vector(2 + (bow * 3), 0);

        var skin = 0xE0AC86u;
        var coat = 0x6B3F68u;
        var coatDark = 0x4E2C4E;
        var gold = 0xD9B062u;

        // The sword at his hip: its scabbard swings up behind him as he bows.
        var angle = Lerp(Lerp(2.20, 2.10, rise), 3.40, bow);
        var swordDir = new Vector(Math.Cos(angle), Math.Sin(angle));
        var hilt = hip + new Vector(6, -6);
        c.DrawLine(P(0x33232C, 6), hilt, hilt + (swordDir * 90));
        c.DrawLine(P(gold, 6), hilt + (swordDir * 84), hilt + (swordDir * 90));

        // Legs: the far one first.
        var footBack = Lerp(new Point(180, 316), new Point(192, 318), rise) - new Vector(0, hop * 0.5);
        var kick = t < TCatch ? Math.Max(0, Math.Sin(t * 9)) * 5 : 0;
        var footFront = Lerp(Lerp(new Point(196, 316 - kick), new Point(226, 318), rise), new Point(248, 318), bow) - new Vector(0, hop * 0.5);
        void Leg(Point foot, uint cloth)
        {
            var knee = Joint(hip, ref foot, 40, 40, -1);
            c.DrawLine(P(cloth, 13), hip, knee);
            c.DrawLine(P(cloth, 11), knee, foot);
            c.DrawLine(P(0x3A2420, 13), Lerp(knee, foot, 0.35), foot);
            c.DrawLine(P(0x5A3A2C, 15), Lerp(knee, foot, 0.32), Lerp(knee, foot, 0.42));
            c.DrawLine(P(0x3A2420, 9), foot, foot + new Vector(13, 1));
        }
        Leg(footBack, 0x8A6A4C);

        // The far arm: braced behind him, then flung back in the bow.
        void Arm(Point from, Point hand, uint sleeve, double side)
        {
            var elbow = Joint(from, ref hand, 30, 28, side);
            c.DrawLine(P(sleeve, 12), from, elbow);
            c.DrawLine(P(sleeve, 10), elbow, hand);
            c.DrawLine(P(gold, 11), Lerp(elbow, hand, 0.72), Lerp(elbow, hand, 0.82));
            c.DrawEllipse(B(skin), null, hand, 5, 5);
        }
        var backHand = Lerp(Lerp(new Point(112, 270), shoulder + new Vector(-6, 52), rise), shoulder + new Vector(-50, -16), bow);
        Arm(shoulder - (front * 4), backHand, (uint)coatDark, 1);
        Leg(footFront, 0xA07C58);

        // Coat: skirts, body, sash and buttons.
        var back = hip - (front * 12);
        var tail = back + new Vector(Lerp(-8, -22, bow), Lerp(30, 24, bow));
        if (rise < 0.5) tail = new Point(hip.X - 20, 274);
        Poly(c, B((uint)coatDark), null, back, hip + (front * 10), hip + new Vector(6, 16), tail);
        Poly(c, B(coat), null,
            hip - (front * 13), shoulder - (front * 15), shoulder + (up * 7), shoulder + (front * 13), hip + (front * 13));
        c.DrawLine(P(gold, 2.2), shoulder + (up * 4) + (front * 7), hip + (front * 9));
        for (var i = 0; i < 4; i++) c.DrawEllipse(B(gold), null, hip + (up * (10 + (i * 11))) + (front * 4), 2, 2);
        c.DrawLine(P(0xB0303C, 8), hip - (front * 12) + (up * 6), hip + (front * 12) + (up * 6));
        c.DrawLine(P(0xB0303C, 5), hip - (front * 11) + (up * 4), hip - (front * 16) - new Vector(2, -18));
        c.DrawLine(P(gold, 4), hilt, hilt - (swordDir * 12));
        c.DrawLine(P(gold, 3), hilt - (new Vector(-swordDir.Y, swordDir.X) * 8), hilt + (new Vector(-swordDir.Y, swordDir.X) * 8));
        // A white collar, and a patch that has seen better days.
        Poly(c, B(0xF2E8D8), null, shoulder + (up * 9) - (front * 6), shoulder + (up * 9) + (front * 9), shoulder - (up * 5) + (front * 8));
        c.DrawRectangle(B(0x8A6A88), null, new Rect(hip.X + (up.X * 24) - 9, hip.Y + (up.Y * 24) - 4, 7, 7));

        // Head, in profile, looking right.
        c.DrawLine(P(skin, 9), shoulder + (up * 6), head);
        c.DrawEllipse(B(0xA9A3A6), null, head + new Vector(-7, 3), 10, 13);
        c.DrawEllipse(B(skin), null, head, 13, 14);
        Poly(c, B(skin), null, head + new Vector(11, -4), head + new Vector(19, 3), head + new Vector(11, 5));
        c.DrawEllipse(B(0xD8786A, 0.55), null, head + new Vector(9, 3), 4, 3.5);
        Curve(c, P(0xB9B3B6, 6), head + new Vector(-9, -8), head + new Vector(-17, 3), head + new Vector(-11, 15));
        var asleep = t < TCatch - 0.1;
        var wink = t > TSmash + 0.35;
        var eye = head + new Vector(6, -3);
        if (asleep || wink) Curve(c, P(0x3A2420, 1.6), eye + new Vector(-3, 0), eye + new Vector(0, wink ? -3 : 2), eye + new Vector(3, 0));
        else
        {
            c.DrawEllipse(B(0xFFFFFF), null, eye, 2.8, 2.6);
            c.DrawEllipse(B(0x2A1A18), null, eye + new Vector(wink ? -1 : 0.9, 0), 1.6, 1.6);
        }
        c.DrawLine(P(0x8E878A, 2), head + new Vector(3, -8 - (perk * 2)), head + new Vector(10, -7 - (perk * 3)));
        // Moustache, grin and a pointed beard.
        Curve(c, P(0x8E878A, 3.5), head + new Vector(12, 6), head + new Vector(5, 8), head + new Vector(0, 4));
        Curve(c, P(0x8E878A, 3), head + new Vector(12, 6), head + new Vector(19, 9), head + new Vector(21, 3));
        if (perk > 0.5) Curve(c, P(0xFFF4E0, 2), head + new Vector(4, 9), head + new Vector(8, 11), head + new Vector(11, 8));
        Poly(c, B(0x9C9598), null, head + new Vector(3, 11), head + new Vector(11, 11), head + new Vector(8, 21));

        // The near hand: idle, catches the purse, weighs it, then sweeps off the hat.
        var lap = new Point(172, 256);
        var catchAt = new Point(188, 236);
        var weigh = Math.Sin((t - TCatch) * 13) * 6 * (t > TCatch && t < TRise ? 1 : 0);
        var hand = Lerp(lap, catchAt, caught) + new Vector(0, weigh);
        hand = Lerp(hand, shoulder + new Vector(10, 48), rise);
        var grab = Smooth((t - TRise - 0.3) / 0.3);
        var hatOn = head + new Vector(Lerp(3, -1, perk), Lerp(-6, -13, perk));
        hand = Lerp(hand, hatOn + new Vector(16, 2), grab);
        var sweep = Smooth((t - TBow) / 0.5);
        hand = Lerp(hand, new Point(282, 270), sweep);
        Arm(shoulder + (front * 3), hand, coat, sweep > 0.5 ? -1 : 1);

        // The hat: tipped over his eyes, pushed back, then off in his hand.
        var holding = t > TRise + 0.6;
        var hatAt = holding ? Lerp(hatOn, hand + new Vector(14, 4), Smooth((t - TBow) / 0.25)) : hatOn;
        var tilt = holding ? Lerp(-0.06, 0.9, sweep) : Lerp(0.42, -0.14, perk);
        using (c.PushTransform(Matrix.CreateRotation(tilt) * Matrix.CreateTranslation(hatAt.X, hatAt.Y)))
        {
            Curve(c, P(0xF2E8D8, 7), new(-6, -10), new(-28, -34), new(-44, -12));
            Curve(c, P(0xD9C8B0, 1.4), new(-6, -10), new(-28, -34), new(-44, -12));
            Poly(c, B(0x33465E), null, new(-12, -1), new(-9, -15), new(9, -16), new(13, -1));
            c.DrawLine(P(gold, 3.5), new(-11, -3), new(12, -3));
            c.DrawEllipse(B(0x2A3A50), null, new Point(1, 1), 24, 5);
        }

        // The purse.
        if (t >= TPurse && t < TRise + 0.15)
        {
            var f = Math.Clamp((t - TPurse) / (TCatch - TPurse), 0, 1);
            var at = t < TCatch
                ? Lerp(new Point(420, 150), hand + new Vector(0, -9), f) - new Vector(0, Math.Sin(Math.PI * f) * 60)
                : hand + new Vector(0, -9);
            c.DrawEllipse(B(0xA5783C), null, at, 9, 8);
            Poly(c, B(0xA5783C), null, at + new Vector(-4, -5), at + new Vector(-6, -13), at + new Vector(6, -13), at + new Vector(4, -5));
            c.DrawLine(P(0x5A3A2C, 2), at + new Vector(-5, -7), at + new Vector(5, -7));
            if (t > TCatch + 0.1)
                for (var i = 0; i < 3; i++)
                {
                    var u = ((t * 1.7) + (i * 0.33)) % 1;
                    var coin = at + new Vector((i - 1) * 9, -14 - (Math.Sin(Math.PI * u) * 18));
                    c.DrawEllipse(B(0xFFD861), P(0xA5783C, 1), coin, 3 * Math.Abs(Math.Cos((t * 9) + i)) + 0.6, 3.4);
                }
        }
    }

    private static FormattedText Words(string text, double size, IBrush brush, FontWeight weight, FontStyle style = FontStyle.Normal) =>
        new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Georgia"), style, weight), size, brush);

    private static void Title(DrawingContext c, double t)
    {
        const double cx = 447, top = 50, begin = TBow + 0.75;
        var panel = Smooth((t - begin) / 0.5);
        if (panel <= 0) return;
        c.DrawRectangle(B(0x2A1630, 0.46 * panel), null, new Rect(cx - 161, top - 2, 322, 148), 14, 14);

        const double size = 66, gap = 6;
        var widths = Heading.Select(ch => Words(ch.ToString(), size, Brushes.White, FontWeight.Bold).WidthIncludingTrailingWhitespace).ToArray();
        var x = cx - ((widths.Sum() + (gap * (Heading.Length - 1))) / 2);
        for (var i = 0; i < Heading.Length; i++)
        {
            var f = Smooth((t - begin - (i * 0.09)) / 0.4);
            var y = top + 2 + ((1 - f) * 14);
            c.DrawText(Words(Heading[i].ToString(), size, B(0x1E0C20, 0.7 * f), FontWeight.Bold), new(x + 2, y + 3));
            c.DrawText(Words(Heading[i].ToString(), size, B(0xFFDE93, f), FontWeight.Bold), new(x, y));
            x += widths[i] + gap;
        }
        var rule = 138 * Smooth((t - begin - 0.6) / 0.6);
        c.DrawLine(P(0xE8C66A, 1.6), new(cx - rule, top + 84), new(cx + rule, top + 84));
        var tag = Words(string.Join("   ", Tagline.Split(' ').Select(w => string.Join(' ', w.ToCharArray()))),
            12.5, B(0xFFF0DC, Smooth((t - begin - 0.9) / 0.5)), FontWeight.Normal);
        c.DrawText(tag, new(cx - (tag.Width / 2), top + 92));
        var quip = Words(Quip, 15.5, B(0xFFD9B0, Smooth((t - begin - 1.5) / 0.7)), FontWeight.Normal, FontStyle.Italic);
        c.DrawText(quip, new(cx - (quip.Width / 2), top + 117));
    }
}
