using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace Switchboard
{
    /// <summary>
    /// A minimal, flat-colour sleeping Shiba Inu for the goodnight screen.
    /// Drawn on a 220 × 120 canvas with plain paths, then scaled to the width asked for.
    /// </summary>
    internal static class SleepingShiba
    {
        static readonly Color Coat = Color.FromRgb(0xE3, 0x9B, 0x55);
        static readonly Color Shade = Color.FromRgb(0xCF, 0x84, 0x43);
        static readonly Color Cream = Color.FromRgb(0xF6, 0xE6, 0xD2);
        static readonly Color Ink = Color.FromRgb(0x3A, 0x2A, 0x1E);

        public static FrameworkElement Create(double width)
        {
            var c = new Canvas { Width = 220, Height = 120 };

            Fill(c, "M72,62 C94,40 152,36 176,58 C190,70 190,94 172,97 L66,97 Z", Coat);                 // body
            Fill(c, "M152,97 C154,84 146,74 130,76 C140,80 146,88 144,97 Z", Shade);                    // back leg
            Fill(c, "M84,97 C96,92 120,91 140,97 Z", Cream);                                          // belly
            Stroke(c, "M166,52 C170,34 198,32 200,50 C202,64 182,68 181,56 C180,49 189,47 191,53", Coat, 10); // curly tail
            Stroke(c, "M187,41 C196,42 198,52 193,57", Cream, 3.2);
            Fill(c, "M62,50 L70,31 L76,54 Z", Shade);                                                 // far ear
            Fill(c, "M84,80 C86,62 76,50 64,48 L58,30 L48,46 C38,50 31,57 27,63 C21,69 15,73 15,80 C15,86 21,90 32,90 L84,93 Z", Coat); // head
            Fill(c, "M57,37 L60,47 L52,46 Z", Cream);                                                 // inner ear
            Fill(c, "M30,62 C23,69 16,73 16,80 C16,86 22,89 32,89 L66,91 C64,80 54,71 42,67 C38,65 34,63 30,62 Z", Cream); // muzzle
            Fill(c, "M64,90 L27,91 C19,91 19,98 27,98 L70,97 Z", Cream);                              // front paws

            var brow = new Ellipse { Width = 6.4, Height = 4.4, Fill = Brush(Cream), RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new RotateTransform(-20) };
            Canvas.SetLeft(brow, 45 - 3.2);
            Canvas.SetTop(brow, 57 - 2.2);
            c.Children.Add(brow);                                                                     // eyebrow dot

            Stroke(c, "M35,65 Q40.5,70 46,64", Ink, 2.4);                                             // closed eye
            var nose = new Ellipse { Width = 5.8, Height = 5.8, Fill = Brush(Ink) };
            Canvas.SetLeft(nose, 16.5 - 2.9);
            Canvas.SetTop(nose, 79 - 2.9);
            c.Children.Add(nose);

            var z = Brush(Color.FromArgb(0xC0, 0xFF, 0xFF, 0xFF));
            Z(c, 84, 40, 12, z);
            Z(c, 95, 28, 16, z);
            Z(c, 111, 14, 10, z);

            // A small moon up by the tail, carried over from the old goodnight screen.
            var moon = new Path
            {
                Data = (Geometry)Application.Current.FindResource("I.Moon"),
                Fill = Brushes.White,
                Stretch = Stretch.Uniform,
                Width = 15,
                Height = 15,
            };
            Canvas.SetLeft(moon, 196);
            Canvas.SetTop(moon, 2);
            c.Children.Add(moon);

            return new Viewbox
            {
                Width = width,
                Height = width * 120 / 220,
                Child = c,
                Effect = new DropShadowEffect { Color = Color.FromRgb(0xFF, 0xBE, 0x78), BlurRadius = 34, ShadowDepth = 0, Opacity = 0.45 },
            };
        }

        static SolidColorBrush Brush(Color c)
        {
            var b = new SolidColorBrush(c);
            b.Freeze();
            return b;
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

        static void Z(Canvas c, double x, double baseline, double size, Brush brush)
        {
            var t = new TextBlock
            {
                Text = "z",
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = size,
                FontWeight = FontWeights.SemiBold,
                Foreground = brush,
            };
            Canvas.SetLeft(t, x);
            Canvas.SetTop(t, baseline - size * 1.05); // SVG positions text by its baseline; WPF by its top
            c.Children.Add(t);
        }
    }
}
