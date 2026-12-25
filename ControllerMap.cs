using System.Windows.Media;

/// <summary>Where each button is on controller.png, on a 1000 x 620 grid.</summary>
static class ControllerMap
{
    private const string Trigger = "M196,98 C196,54 212,36 250,36 C288,36 304,54 304,98 Z";
    private const string Bumper = "M184,146 C186,130 192,118 206,111 C220,105 235,104 250,104 C280,104 312,110 316,143 C296,133 206,128 184,146 Z";
    private const string TouchpadOutline = "M384,147 H616 V280 Q616,296 600,296 H400 Q384,296 384,280 Z";
    private const string Arm = "M215,200 Q215,194 221,194 L249,194 Q255,194 255,200 L255,234 L235,256 L215,234 Z";

    public static IReadOnlyDictionary<Ds4Button, Geometry> Shapes { get; } = new Dictionary<Ds4Button, Geometry>
    {
        [Ds4Button.L2] = Shape(Trigger),
        [Ds4Button.R2] = Shape(Trigger, Mirror),
        [Ds4Button.L1] = Shape(Bumper),
        [Ds4Button.R1] = Shape(Bumper, Mirror),
        [Ds4Button.Up] = Shape(Arm),
        [Ds4Button.Right] = Shape(Arm, Turn(90)),
        [Ds4Button.Down] = Shape(Arm, Turn(180)),
        [Ds4Button.Left] = Shape(Arm, Turn(270)),
        [Ds4Button.Touchpad] = Shape(TouchpadOutline),
        [Ds4Button.Share] = Pill(345),
        [Ds4Button.Options] = Pill(639),
        [Ds4Button.Triangle] = Circle(765, 214, 25),
        [Ds4Button.Circle] = Circle(816, 265, 25),
        [Ds4Button.Cross] = Circle(765, 316, 25),
        [Ds4Button.Square] = Circle(714, 265, 25),
        [Ds4Button.L3] = Circle(372, 396, 52),
        [Ds4Button.R3] = Circle(628, 396, 52),
        [Ds4Button.PS] = Circle(500, 394, 19),
    };

    private static Transform Mirror => new MatrixTransform(-1, 0, 0, 1, 1000, 0);

    private static Transform Turn(double angle) => new RotateTransform(angle, 235, 265);

    private static Geometry Shape(string data, Transform? transform = null)
    {
        var geometry = PathGeometry.CreateFromGeometry(Geometry.Parse(data));
        geometry.Transform = transform ?? Transform.Identity;
        return geometry;
    }

    private static Geometry Circle(double x, double y, double radius) =>
        new EllipseGeometry(new System.Windows.Point(x, y), radius, radius);

    private static Geometry Pill(double x) =>
        new RectangleGeometry(new System.Windows.Rect(x, 176, 16, 36), 8, 8);
}
