using System.Windows.Media;

/// <summary>Where each button is on the controller pictures, on a 1000 x 620 grid.</summary>
static class ControllerMap
{
    private const string Trigger = "M196,98 C196,54 212,36 250,36 C288,36 304,54 304,98 Z";
    private const string Bumper = "M184,146 C186,130 192,118 206,111 C220,105 235,104 250,104 C280,104 312,110 316,143 C296,133 206,128 184,146 Z";
    private const string TouchpadOutline = "M384,147 H616 V280 Q616,296 600,296 H400 Q384,296 384,280 Z";
    private const string Arm = "M215,200 Q215,194 221,194 L249,194 Q255,194 255,200 L255,234 L235,256 L215,234 Z";

    public static IReadOnlyDictionary<PadButton, Geometry> For(PadKind kind) => kind == PadKind.Xbox ? Xbox : PS4;

    // There is no touchpad here, and Windows does not report the Series X|S share button.
    private static readonly Dictionary<PadButton, Geometry> Xbox = new()
    {
        [PadButton.L2] = Shape(Trigger),
        [PadButton.R2] = Shape(Trigger, Mirror),
        [PadButton.L1] = Shape(Bumper),
        [PadButton.R1] = Shape(Bumper, Mirror),
        [PadButton.Up] = Shape(Arm, XboxArm(0)),
        [PadButton.Right] = Shape(Arm, XboxArm(90)),
        [PadButton.Down] = Shape(Arm, XboxArm(180)),
        [PadButton.Left] = Shape(Arm, XboxArm(270)),
        [PadButton.Share] = Circle(446, 245, 15),
        [PadButton.Options] = Circle(554, 245, 15),
        [PadButton.Triangle] = Circle(738, 194, 25),
        [PadButton.Circle] = Circle(789, 245, 25),
        [PadButton.Cross] = Circle(738, 296, 25),
        [PadButton.Square] = Circle(687, 245, 25),
        [PadButton.L3] = Circle(262, 245, 52),
        [PadButton.R3] = Circle(612, 385, 52),
        [PadButton.PS] = Circle(500, 192, 25),
    };

    private static readonly Dictionary<PadButton, Geometry> PS4 = new()
    {
        [PadButton.L2] = Shape(Trigger),
        [PadButton.R2] = Shape(Trigger, Mirror),
        [PadButton.L1] = Shape(Bumper),
        [PadButton.R1] = Shape(Bumper, Mirror),
        [PadButton.Up] = Shape(Arm),
        [PadButton.Right] = Shape(Arm, Turn(90)),
        [PadButton.Down] = Shape(Arm, Turn(180)),
        [PadButton.Left] = Shape(Arm, Turn(270)),
        [PadButton.Touchpad] = Shape(TouchpadOutline),
        [PadButton.Share] = Pill(345),
        [PadButton.Options] = Pill(639),
        [PadButton.Triangle] = Circle(765, 214, 25),
        [PadButton.Circle] = Circle(816, 265, 25),
        [PadButton.Cross] = Circle(765, 316, 25),
        [PadButton.Square] = Circle(714, 265, 25),
        [PadButton.L3] = Circle(372, 396, 52),
        [PadButton.R3] = Circle(628, 396, 52),
        [PadButton.PS] = Circle(500, 394, 19),
    };

    private static Transform Mirror => new MatrixTransform(-1, 0, 0, 1, 1000, 0);

    private static Transform Turn(double angle) => new RotateTransform(angle, 235, 265);

    /// <summary>The PS4 arm, moved to the Xbox D-pad and made slightly smaller.</summary>
    private static Transform XboxArm(double angle)
    {
        var matrix = Matrix.Identity;
        matrix.RotateAt(angle, 235, 265);
        matrix.ScaleAt(0.85, 0.85, 235, 265);
        matrix.Translate(153, 120);
        return new MatrixTransform(matrix);
    }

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
