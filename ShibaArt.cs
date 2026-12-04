using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Switchboard
{
    internal enum ShibaPose
    {
        /// <summary>Lying down, eyes closed (the goodnight screen).</summary>
        Asleep,
        /// <summary>Lying down, eyes open, a small smile.</summary>
        Awake,
        /// <summary>Lying down, heavy eyelids, a little yawn.</summary>
        Sleepy,
        /// <summary>Standing up, ready for a walk.</summary>
        Standing,
    }

    /// <summary>
    /// Switchboard's mascot: a minimal, flat-colour Shiba Inu drawn with plain paths on a 220 × 120 canvas.
    /// Every pose shares the same head, colours and curly tail so they read as the same dog.
    /// </summary>
    internal static class ShibaArt
    {
        public const double CanvasWidth = 220, CanvasHeight = 120;

        static readonly Color Coat = Color.FromRgb(0xE3, 0x9B, 0x55);
        static readonly Color Shade = Color.FromRgb(0xCF, 0x84, 0x43);
        static readonly Color Cream = Color.FromRgb(0xF6, 0xE6, 0xD2);
        static readonly Color PawShade = Color.FromRgb(0xE8, 0xD5, 0xBF);
        static readonly Color Ink = Color.FromRgb(0x3A, 0x2A, 0x1E);
        static readonly Color Tongue = Color.FromRgb(0xD9, 0x70, 0x6B);

        /// <summary>A new 220 × 120 canvas with the Shiba in <paramref name="pose"/>.</summary>
        public static Canvas Create(ShibaPose pose)
        {
            var c = new Canvas { Width = CanvasWidth, Height = CanvasHeight };
            if (pose == ShibaPose.Standing) DrawStanding(c);
            else DrawLying(c, pose);
            return c;
        }

        /// <summary>The Shiba scaled to <paramref name="width"/>, keeping its proportions.</summary>
        public static Viewbox CreateSized(ShibaPose pose, double width) => new Viewbox
        {
            Width = width,
            Height = width * CanvasHeight / CanvasWidth,
            Child = Create(pose),
        };

        // ---------- lying down ----------

        static void DrawLying(Canvas c, ShibaPose pose)
        {
            Fill(c, "M72,62 C94,40 152,36 176,58 C190,70 190,94 172,97 L66,97 Z", Coat);                 // body
            Fill(c, "M152,97 C154,84 146,74 130,76 C140,80 146,88 144,97 Z", Shade);                    // back leg
            Fill(c, "M84,97 C96,92 120,91 140,97 Z", Cream);                                          // belly
            Tail(c, 0, 0);
            Head(c);
            Fill(c, "M64,90 L27,91 C19,91 19,98 27,98 L70,97 Z", Cream);                              // front paws
            Face(c, pose);
        }

        // ---------- standing ----------

        static void DrawStanding(Canvas c)
        {
            Leg(c, 84, 70, 38, Shade, PawShade);                                                       // far legs
            Leg(c, 138, 70, 38, Shade, PawShade);
            Tail(c, -12, -4);
            Fill(c, "M60,50 C62,40 72,34 82,40 C92,44 110,44 128,44 C148,44 160,48 162,60 C164,70 158,78 146,78 L92,78 C78,78 70,72 66,64 Z", Coat); // body + neck
            Fill(c, "M60,50 C64,60 70,70 84,76 L92,78 C80,70 74,60 72,50 Z", Cream);                   // chest
            Fill(c, "M94,78 C104,74 128,74 140,78 Z", Cream);                                         // belly
            Leg(c, 94, 70, 40, Coat, Cream);                                                           // near legs
            Leg(c, 148, 68, 42, Coat, Cream);

            // The lying head, a little smaller and lifted onto the neck.
            var head = new Canvas { Width = CanvasWidth, Height = CanvasHeight };
            Head(head);
            Face(head, ShibaPose.Awake);
            head.RenderTransform = new TransformGroup { Children = { new ScaleTransform(0.82, 0.82), new TranslateTransform(18, -22) } };
            c.Children.Add(head);
        }

        static void Leg(Canvas c, double x, double top, double height, Color leg, Color paw)
        {
            Add(c, new Rectangle { Width = 10, Height = height, RadiusX = 5, RadiusY = 5, Fill = Brush(leg) }, x, top);
            Add(c, new Rectangle { Width = 10, Height = 8, RadiusX = 4, RadiusY = 4, Fill = Brush(paw) }, x, top + height - 8);
        }

        // ---------- shared parts ----------

        static void Tail(Canvas c, double dx, double dy)
        {
            var tail = new Canvas();
            Stroke(tail, "M166,52 C170,34 198,32 200,50 C202,64 182,68 181,56 C180,49 189,47 191,53", Coat, 10);
            Stroke(tail, "M187,41 C196,42 198,52 193,57", Cream, 3.2);
            tail.RenderTransform = new TranslateTransform(dx, dy);
            c.Children.Add(tail);
        }

        static void Head(Canvas c)
        {
            Fill(c, "M62,50 L70,31 L76,54 Z", Shade);                                                 // far ear
            Fill(c, "M84,80 C86,62 76,50 64,48 L58,30 L48,46 C38,50 31,57 27,63 C21,69 15,73 15,80 C15,86 21,90 32,90 L84,93 Z", Coat); // head
            Fill(c, "M57,37 L60,47 L52,46 Z", Cream);                                                 // inner ear
            Fill(c, "M30,62 C23,69 16,73 16,80 C16,86 22,89 32,89 L66,91 C64,80 54,71 42,67 C38,65 34,63 30,62 Z", Cream); // muzzle
            var brow = new Ellipse { Width = 6.4, Height = 4.4, Fill = Brush(Cream), RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new RotateTransform(-20) };
            Add(c, brow, 45 - 3.2, 57 - 2.2);                                                         // eyebrow dot
            Add(c, new Ellipse { Width = 5.8, Height = 5.8, Fill = Brush(Ink) }, 16.5 - 2.9, 79 - 2.9); // nose
        }

        static void Face(Canvas c, ShibaPose pose)
        {
            switch (pose)
            {
                case ShibaPose.Asleep:
                    Stroke(c, "M35,65 Q40.5,70 46,64", Ink, 2.4);                                     // closed eye
                    break;
                case ShibaPose.Awake:
                    Add(c, new Ellipse { Width = 5.8, Height = 6.8, Fill = Brush(Ink) }, 41 - 2.9, 65 - 3.4); // open eye
                    Add(c, new Ellipse { Width = 1.8, Height = 1.8, Fill = Brushes.White }, 42 - 0.9, 63.8 - 0.9);
                    Stroke(c, "M22,84 Q27,87 31,84", Ink, 1.8);                                       // smile
                    break;
                case ShibaPose.Sleepy:
                    Stroke(c, "M35.5,65.5 Q40.5,63.5 46,65", Ink, 2.2);                                // heavy eyelid
                    Stroke(c, "M36.5,66 Q41,68.5 45.5,66", Ink, 1.6);
                    Add(c, new Ellipse { Width = 7.2, Height = 5.6, Fill = Brush(Ink) }, 27 - 3.6, 85.5 - 2.8); // little yawn
                    Add(c, new Ellipse { Width = 4, Height = 2.2, Fill = Brush(Tongue) }, 27 - 2, 86.4 - 1.1);
                    break;
            }
        }

        // ---------- drawing helpers ----------

        public static SolidColorBrush Brush(Color c)
        {
            var b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        static void Add(Canvas c, UIElement e, double x, double y)
        {
            Canvas.SetLeft(e, x);
            Canvas.SetTop(e, y);
            c.Children.Add(e);
        }

        static void Fill(Canvas c, string data, Color color) =>
            c.Children.Add(new Path { Data = Geometry.Parse(data), Fill = Brush(color) });

        static void Stroke(Canvas c, string data, Color color, double thickness) =>
            c.Children.Add(new Path
            {
                Data = Geometry.Parse(data),
                Stroke = Brush(color),
                StrokeThickness = thickness,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
            });
    }
}
