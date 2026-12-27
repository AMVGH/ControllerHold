using System.Windows;
using System.Windows.Media;

/// <summary>Where each button is on the controller pictures, on a 1000 x 620 grid.</summary>
static class ControllerMap
{
    private const string Trigger = "M188,124 C182,84 198,56 236,51 C278,47 304,62 309,92 L311,109 C292,101 268,99 240,102 C214,105 196,112 188,124 Z";
    private const string Bumper = "M189,152 C184,126 204,106 240,102 C290,97 330,106 348,132 L349,141 C318,125 232,122 196,150 Z";
    private const string Ps4Touchpad = "M384,147 H616 V280 Q616,296 600,296 H400 Q384,296 384,280 Z";
    private const string Ps5Touchpad = "M376,141 H624 C622,200 616,250 606,274 Q602,284 590,284 H410 Q398,284 394,274 C384,250 378,200 376,141 Z";
    private const string Arm = "M212,199 Q212,191 220,191 L250,191 Q258,191 258,199 L258,232 L235,256 L212,232 Z";

    public static IReadOnlyDictionary<PadButton, Geometry> For(PadKind kind) => kind switch
    {
        PadKind.PS5 => PS5,
        PadKind.Xbox => Xbox,
        PadKind.Standard => Standard,
        _ => PS4,
    };

    // There is no touchpad here, and Windows does not report the Series X|S share button.
    private static readonly Dictionary<PadButton, Geometry> Xbox = Common(388, 385, 738, 245, new(262, 245), new(612, 385), new()
    {
        [PadButton.Share] = Circle(446, 245, 15),
        [PadButton.Options] = Circle(554, 245, 15),
        [PadButton.PS] = Circle(500, 192, 25),
    });

    private static readonly Dictionary<PadButton, Geometry> PS4 = Common(235, 265, 765, 265, new(372, 396), new(628, 396), new()
    {
        [PadButton.Touchpad] = Shape(Ps4Touchpad),
        [PadButton.Share] = Pill(353, 194, 16, 36),
        [PadButton.Options] = Pill(647, 194, 16, 36),
        [PadButton.PS] = Circle(500, 394, 19),
    });

    private static readonly Dictionary<PadButton, Geometry> PS5 = Common(232, 262, 768, 262, new(384, 392), new(616, 392), new()
    {
        [PadButton.Touchpad] = Shape(Ps5Touchpad),
        [PadButton.Share] = Pill(340, 186, 16, 36),
        [PadButton.Options] = Pill(660, 186, 16, 36),
        [PadButton.PS] = Circle(500, 384, 19),
    });

    private static readonly Dictionary<PadButton, Geometry> Standard = Common(235, 265, 765, 265, new(376, 392), new(624, 392), new()
    {
        [PadButton.Share] = Pill(440, 246, 44, 16),
        [PadButton.Options] = Pill(560, 246, 44, 16),
        [PadButton.PS] = Circle(500, 320, 21),
    });

    /// <summary>The parts that every controller has. The D-pad and face buttons are given by their middle.</summary>
    private static Dictionary<PadButton, Geometry> Common(
        double padX, double padY, double faceX, double faceY, Point leftStick, Point rightStick, Dictionary<PadButton, Geometry> others) => new(others)
    {
        [PadButton.L2] = Shape(Trigger),
        [PadButton.R2] = Shape(Trigger, Mirror),
        [PadButton.L1] = Shape(Bumper),
        [PadButton.R1] = Shape(Bumper, Mirror),
        [PadButton.Up] = Shape(Arm, Turn(0, padX, padY)),
        [PadButton.Right] = Shape(Arm, Turn(90, padX, padY)),
        [PadButton.Down] = Shape(Arm, Turn(180, padX, padY)),
        [PadButton.Left] = Shape(Arm, Turn(270, padX, padY)),
        [PadButton.Triangle] = Circle(faceX, faceY - 51, 25),
        [PadButton.Circle] = Circle(faceX + 51, faceY, 25),
        [PadButton.Cross] = Circle(faceX, faceY + 51, 25),
        [PadButton.Square] = Circle(faceX - 51, faceY, 25),
        [PadButton.L3] = Circle(leftStick.X, leftStick.Y, 52),
        [PadButton.R3] = Circle(rightStick.X, rightStick.Y, 52),
    };

    private static Transform Mirror => new MatrixTransform(-1, 0, 0, 1, 1000, 0);

    /// <summary>Turns the arm of the D-pad and moves it to the pad's middle, as draw-pictures.ps1 does.</summary>
    private static Transform Turn(double angle, double x, double y)
    {
        var matrix = Matrix.Identity;
        matrix.RotateAt(angle, 235, 265);
        matrix.ScaleAt(0.85, 0.85, 235, 265);
        matrix.Translate(x - 235, y - 265);
        return new MatrixTransform(matrix);
    }

    private static Geometry Shape(string data, Transform? transform = null)
    {
        var geometry = PathGeometry.CreateFromGeometry(Geometry.Parse(data));
        geometry.Transform = transform ?? Transform.Identity;
        return geometry;
    }

    private static Geometry Circle(double x, double y, double radius) => new EllipseGeometry(new Point(x, y), radius, radius);

    private static Geometry Pill(double x, double y, double width, double height) =>
        new RectangleGeometry(new Rect(x - width / 2, y - height / 2, width, height), 8, 8);
}
