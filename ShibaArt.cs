using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace Switchboard
{
    internal enum ShibaPose
    {
        /// <summary>Lying down, eyes closed, breathing slowly (the goodnight screen).</summary>
        Asleep,
        /// <summary>Lying down, happy: wags in little bursts, blinks, tilts its head.</summary>
        Awake,
        /// <summary>Lying down, fidgety: quick wagging, looking around, tapping its paws.</summary>
        Restless,
        /// <summary>Lying down at bedtime: nodding off and yawning.</summary>
        Sleepy,
        /// <summary>Standing and trotting along, ready for a walk.</summary>
        Walking,
        /// <summary>Standing in the grass, sniffing, with a butterfly about.</summary>
        Grass,
    }

    /// <summary>The Shiba in a box of the given width. It moves while it's on screen (unless Windows' animations are off).</summary>
    internal sealed class ShibaView : Viewbox
    {
        readonly ShibaRig rig;

        public ShibaView(ShibaPose pose, double width)
        {
            rig = ShibaArt.Build(pose);
            Width = width;
            Height = width * ShibaArt.CanvasHeight / ShibaArt.CanvasWidth;
            Child = rig.Stage;
            IsVisibleChanged += (s, e) =>
            {
                if (IsVisible && SystemParameters.ClientAreaAnimation) rig.Start();
                else rig.Stop();
            };
        }
    }

    /// <summary>A drawn Shiba plus the looping animations for its pose. Nothing moves until <see cref="Start"/>.</summary>
    internal sealed class ShibaRig
    {
        public Canvas Stage { get; } = new Canvas { Width = ShibaArt.CanvasWidth, Height = ShibaArt.CanvasHeight };

        readonly List<(IAnimatable Target, DependencyProperty Property, AnimationTimeline Animation, TimeSpan Phase)> loops = new();
        readonly List<(IAnimatable Target, DependencyProperty Property, AnimationClock Clock)> running = new();

        public bool IsRunning => running.Count > 0;

        /// <summary>Adds an animation that repeats forever, starting <paramref name="phaseSeconds"/> into its cycle.</summary>
        public void Loop(IAnimatable target, DependencyProperty property, AnimationTimeline animation, double phaseSeconds = 0)
        {
            animation.RepeatBehavior = RepeatBehavior.Forever;
            Timeline.SetDesiredFrameRate(animation, 30);   // gentle motion doesn't need more, and it keeps the CPU quiet
            animation.Freeze();
            loops.Add((target, property, animation, TimeSpan.FromSeconds(phaseSeconds)));
        }

        public void Start()
        {
            if (IsRunning) return;
            foreach (var (target, property, animation, phase) in loops)
            {
                var clock = animation.CreateClock();
                target.ApplyAnimationClock(property, clock);
                if (phase > TimeSpan.Zero) clock.Controller.Seek(phase, TimeSeekOrigin.BeginTime);
                running.Add((target, property, clock));
            }
        }

        public void Stop()
        {
            foreach (var (target, property, clock) in running)
            {
                clock.Controller?.Stop();
                target.ApplyAnimationClock(property, null);
            }
            running.Clear();
        }

        /// <summary>Key frames over <paramref name="seconds"/>, each (fraction of the cycle, value), eased in and out.</summary>
        public static DoubleAnimationUsingKeyFrames Keys(double seconds, params (double At, double Value)[] keys)
        {
            var a = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromSeconds(seconds) };
            foreach (var (at, value) in keys)
                a.KeyFrames.Add(new SplineDoubleKeyFrame(value, KeyTime.FromPercent(at), new KeySpline(0.4, 0, 0.6, 1)));
            return a;
        }

        /// <summary>A steady straight-line move from one value to another, repeated (for scrolling).</summary>
        public static DoubleAnimation Linear(double from, double to, double seconds) => new DoubleAnimation(from, to, TimeSpan.FromSeconds(seconds));
    }

    /// <summary>
    /// Switchboard's mascot: a minimal, flat-colour Shiba Inu drawn with plain paths on a 220 × 120 canvas.
    /// Every pose shares the same head, colours and curly tail so they read as the same dog, and each
    /// pose has its own little animation.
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
        static readonly Color GrassLight = Color.FromRgb(0x84, 0xBC, 0x6A);
        static readonly Color GrassDark = Color.FromRgb(0x5F, 0x9C, 0x52);
        static readonly Color Wing = Color.FromRgb(0xA9, 0x96, 0xE6);
        static readonly Color WingLight = Color.FromRgb(0xC9, 0xBC, 0xF2);
        static readonly Color Ground = Color.FromArgb(0x60, 0x9A, 0x9A, 0x9A);

        /// <summary>A still 220 × 120 canvas with the Shiba in <paramref name="pose"/>.</summary>
        public static Canvas Create(ShibaPose pose) => Build(pose).Stage;

        /// <summary>The Shiba in <paramref name="pose"/> with its animations ready to start.</summary>
        public static ShibaRig Build(ShibaPose pose)
        {
            var rig = new ShibaRig();
            if (pose == ShibaPose.Walking || pose == ShibaPose.Grass) DrawStanding(rig, pose);
            else DrawLying(rig, pose);
            return rig;
        }

        // ---------- lying down ----------

        static void DrawLying(ShibaRig rig, ShibaPose pose)
        {
            var c = rig.Stage;

            var body = Group(c);
            Fill(body, "M72,62 C94,40 152,36 176,58 C190,70 190,94 172,97 L66,97 Z", Coat);           // body
            Fill(body, "M152,97 C154,84 146,74 130,76 C140,80 146,88 144,97 Z", Shade);              // back leg
            Fill(body, "M84,97 C96,92 120,91 140,97 Z", Cream);                                    // belly
            var breathe = new ScaleTransform(1, 1, 125, 97);
            body.RenderTransform = breathe;

            var tail = Tail(c);
            var tailTurn = new RotateTransform(0, 168, 57);
            tail.RenderTransform = tailTurn;

            var head = Group(c);
            var farEar = Group(head);
            Fill(farEar, "M62,50 L70,31 L76,54 Z", Shade);
            var earTurn = new RotateTransform(0, 70, 52);
            farEar.RenderTransform = earTurn;
            HeadShape(head);
            var face = Face(head, pose);
            var headTurn = new RotateTransform(0, 80, 88);
            var headLift = new TranslateTransform();
            head.RenderTransform = new TransformGroup { Children = { headTurn, headLift } };

            var paws = Group(c);
            Fill(paws, "M64,90 L27,91 C19,91 19,98 27,98 L70,97 Z", Cream);                        // front paws
            var pawShift = new TranslateTransform();
            paws.RenderTransform = pawShift;

            switch (pose)
            {
                case ShibaPose.Asleep:
                    // Slow, deep breaths; the head rises a touch with each one, and an ear twitches in a dream.
                    rig.Loop(breathe, ScaleTransform.ScaleYProperty, ShibaRig.Keys(4, (0, 1), (0.45, 1.045), (1, 1)));
                    rig.Loop(headLift, TranslateTransform.YProperty, ShibaRig.Keys(4, (0, 0), (0.45, -1), (1, 0)));
                    rig.Loop(earTurn, RotateTransform.AngleProperty, ShibaRig.Keys(11, (0, 0), (0.70, 0), (0.72, -9), (0.74, 0), (0.76, -6), (0.78, 0), (1, 0)));
                    rig.Loop(tailTurn, RotateTransform.AngleProperty, ShibaRig.Keys(4, (0, 0), (0.45, 2), (1, 0)));
                    break;

                case ShibaPose.Awake:
                    // Content: little bursts of wagging, blinks, the odd head tilt and ear flick.
                    rig.Loop(breathe, ScaleTransform.ScaleYProperty, ShibaRig.Keys(3, (0, 1), (0.45, 1.03), (1, 1)));
                    rig.Loop(tailTurn, RotateTransform.AngleProperty, ShibaRig.Keys(3.4,
                        (0, 0), (0.05, 11), (0.12, -8), (0.19, 11), (0.26, -8), (0.33, 11), (0.40, 0), (1, 0)));
                    Blink(rig, face, 4.3, 0.2);
                    rig.Loop(headTurn, RotateTransform.AngleProperty, ShibaRig.Keys(8, (0, 0), (0.50, 0), (0.56, 4), (0.78, 4), (0.86, 0), (1, 0)));
                    rig.Loop(earTurn, RotateTransform.AngleProperty, ShibaRig.Keys(6.5, (0, 0), (0.30, 0), (0.33, -10), (0.36, 0), (1, 0)));
                    break;

                case ShibaPose.Restless:
                    // Fidgety: wagging non-stop, looking this way and that, tapping its paws, ears flicking.
                    rig.Loop(breathe, ScaleTransform.ScaleYProperty, ShibaRig.Keys(2, (0, 1), (0.45, 1.03), (1, 1)));
                    rig.Loop(tailTurn, RotateTransform.AngleProperty, ShibaRig.Keys(0.42, (0, -9), (0.5, 12), (1, -9)));
                    Blink(rig, face, 2.9, 0.4);
                    rig.Loop(headTurn, RotateTransform.AngleProperty, ShibaRig.Keys(3.6,
                        (0, 0), (0.12, 5), (0.38, 5), (0.50, -3), (0.76, -3), (0.88, 0), (1, 0)));
                    rig.Loop(pawShift, TranslateTransform.XProperty, ShibaRig.Keys(1.3,
                        (0, 0), (0.10, -2.5), (0.20, 0), (0.30, -2.5), (0.40, 0), (1, 0)));
                    rig.Loop(earTurn, RotateTransform.AngleProperty, ShibaRig.Keys(2.4, (0, 0), (0.60, 0), (0.65, -11), (0.70, 0), (1, 0)));
                    break;

                case ShibaPose.Sleepy:
                    // Bedtime: the head slowly droops, then jerks back up; a big yawn now and then.
                    rig.Loop(breathe, ScaleTransform.ScaleYProperty, ShibaRig.Keys(3.6, (0, 1), (0.45, 1.04), (1, 1)));
                    rig.Loop(headTurn, RotateTransform.AngleProperty, ShibaRig.Keys(7,
                        (0, 0), (0.55, -7), (0.72, -7.5), (0.77, 1.5), (0.84, 0), (1, 0)));
                    rig.Loop(tailTurn, RotateTransform.AngleProperty, ShibaRig.Keys(4.5, (0, -3), (0.5, 3), (1, -3)));
                    if (face.Mouth != null)
                        rig.Loop(face.Mouth, ScaleTransform.ScaleYProperty, ShibaRig.Keys(7,
                            (0, 0.2), (0.10, 0.2), (0.20, 1.15), (0.34, 1.15), (0.44, 0.2), (1, 0.2)), 0);
                    break;
            }
        }

        // ---------- standing ----------

        static void DrawStanding(ShibaRig rig, ShibaPose pose)
        {
            var c = rig.Stage;
            bool walking = pose == ShibaPose.Walking;

            if (walking) GroundDashes(rig, c);
            else GrassTuft(rig, c, 150, 111, 1.0, 0.4);                                               // behind the back legs

            var farFront = Leg(c, 84, 70, 38, Shade, PawShade);
            var farBack = Leg(c, 138, 70, 38, Shade, PawShade);

            var bob = new TranslateTransform();
            var torso = Group(c);
            var tail = Tail(torso);
            var tailTurn = new RotateTransform(0, 155, 51);                                          // about its base, once moved
            tail.RenderTransform = new TransformGroup { Children = { new TranslateTransform(-12, -4), tailTurn } };
            Fill(torso, "M60,50 C62,40 72,34 82,40 C92,44 110,44 128,44 C148,44 160,48 162,60 C164,70 158,78 146,78 L92,78 C78,78 70,72 66,64 Z", Coat); // body + neck
            Fill(torso, "M60,50 C64,60 70,70 84,76 L92,78 C80,70 74,60 72,50 Z", Cream);             // chest
            Fill(torso, "M94,78 C104,74 128,74 140,78 Z", Cream);                                   // belly
            torso.RenderTransform = bob;

            var nearFront = Leg(c, 94, 70, 40, Coat, Cream);
            var nearBack = Leg(c, 148, 68, 42, Coat, Cream);

            // The lying head, a little smaller and lifted onto the neck.
            var inner = Group(null);
            var farEar = Group(inner);
            Fill(farEar, "M62,50 L70,31 L76,54 Z", Shade);
            HeadShape(inner);
            var face = Face(inner, ShibaPose.Awake);
            inner.RenderTransform = new TransformGroup { Children = { new ScaleTransform(0.82, 0.82), new TranslateTransform(18, -22) } };
            var head = Group(c);
            head.Children.Add(inner);
            var headTurn = new RotateTransform(0, 84, 48);
            head.RenderTransform = new TransformGroup { Children = { headTurn, bob } };

            Blink(rig, face, walking ? 3.6 : 4.6, 0.3);

            if (walking)
            {
                // A happy trot: legs swing in diagonal pairs, the body bobs twice a stride, the tail wags along.
                const double stride = 0.6;
                var a = ShibaRig.Keys(stride, (0, 0), (0.25, 13), (0.5, 0), (0.75, -13), (1, 0));
                var b = ShibaRig.Keys(stride, (0, 0), (0.25, -13), (0.5, 0), (0.75, 13), (1, 0));
                rig.Loop(nearFront, RotateTransform.AngleProperty, a);
                rig.Loop(farBack, RotateTransform.AngleProperty, a.Clone());
                rig.Loop(farFront, RotateTransform.AngleProperty, b);
                rig.Loop(nearBack, RotateTransform.AngleProperty, b.Clone());
                rig.Loop(bob, TranslateTransform.YProperty, ShibaRig.Keys(stride / 2, (0, 0), (0.5, -1.8), (1, 0)));
                rig.Loop(tailTurn, RotateTransform.AngleProperty, ShibaRig.Keys(stride, (0, -8), (0.5, 9), (1, -8)));
            }
            else
            {
                // Out in the grass: a slow happy wag, a good sniff now and then, a butterfly drifting by.
                GrassTuft(rig, c, 24, 111, 1.15, 0);
                GrassTuft(rig, c, 44, 111, 0.85, 0.9);
                GrassTuft(rig, c, 118, 111, 0.8, 1.5);
                rig.Loop(bob, TranslateTransform.YProperty, ShibaRig.Keys(3, (0, 0), (0.45, -0.8), (1, 0)));
                rig.Loop(tailTurn, RotateTransform.AngleProperty, ShibaRig.Keys(1.5, (0, -6), (0.5, 7), (1, -6)));
                rig.Loop(headTurn, RotateTransform.AngleProperty, ShibaRig.Keys(6,
                    (0, 0), (0.40, 0), (0.52, -13), (0.58, -10), (0.64, -13), (0.70, -10), (0.76, -13), (0.88, 0), (1, 0)));
                Butterfly(rig, c);
            }
        }

        /// <summary>A leg that swings from the hip. Returns its rotation so it can be animated.</summary>
        static RotateTransform Leg(Canvas c, double x, double top, double height, Color leg, Color paw)
        {
            var g = Group(c);
            Add(g, new Rectangle { Width = 10, Height = height, RadiusX = 5, RadiusY = 5, Fill = Brush(leg) }, x, top);
            Add(g, new Rectangle { Width = 10, Height = 8, RadiusX = 4, RadiusY = 4, Fill = Brush(paw) }, x, top + height - 8);
            var turn = new RotateTransform(0, x + 5, top + 4);
            g.RenderTransform = turn;
            return turn;
        }

        /// <summary>Little dashes on the ground sliding back under the feet, so the trot goes somewhere.</summary>
        static void GroundDashes(ShibaRig rig, Canvas c)
        {
            const double gap = 16;
            var strip = new Canvas
            {
                Width = 130,
                Height = 10,
                ClipToBounds = true,
                OpacityMask = new LinearGradientBrush
                {
                    StartPoint = new Point(0, 0),
                    EndPoint = new Point(1, 0),
                    GradientStops = { new GradientStop(Colors.Transparent, 0), new GradientStop(Colors.Black, 0.25), new GradientStop(Colors.Black, 0.75), new GradientStop(Colors.Transparent, 1) },
                },
            };
            Add(c, strip, 54, 106);
            var dashes = Group(strip);
            for (double x = -gap; x < 130 + gap; x += gap)
                dashes.Children.Add(new Line { X1 = x, Y1 = 5, X2 = x + 7, Y2 = 5, Stroke = Brush(Ground), StrokeThickness = 2, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
            var slide = new TranslateTransform();
            dashes.RenderTransform = slide;
            rig.Loop(slide, TranslateTransform.XProperty, ShibaRig.Linear(0, -gap, 0.6));
        }

        /// <summary>A tuft of three grass blades rooted at (x, y), swaying in the breeze.</summary>
        static void GrassTuft(ShibaRig rig, Canvas c, double x, double y, double size, double phase)
        {
            var g = Group(null);
            Fill(g, "M-4,0 Q-7,-8 -10,-13 Q-4,-9 -1,0 Z", GrassDark);
            Fill(g, "M-2,0 Q-1,-10 1,-18 Q3,-9 2.5,0 Z", GrassLight);
            Fill(g, "M1,0 Q5,-7 9,-11 Q4,-6 4.5,0 Z", GrassDark);
            var sway = new RotateTransform(0);
            g.RenderTransform = new TransformGroup { Children = { new ScaleTransform(size, size), sway } };
            Add(c, g, x, y);
            rig.Loop(sway, RotateTransform.AngleProperty, ShibaRig.Keys(2.8, (0, -5), (0.5, 6), (1, -5)), phase);
        }

        /// <summary>A small butterfly fluttering a loop in front of the Shiba's nose.</summary>
        static void Butterfly(ShibaRig rig, Canvas c)
        {
            var fly = Group(null);
            var wings = Group(fly);
            Add(wings, new Ellipse { Width = 6, Height = 7, Fill = Brush(Wing) }, -6, -6);
            Add(wings, new Ellipse { Width = 6, Height = 7, Fill = Brush(Wing) }, 0, -6);
            Add(wings, new Ellipse { Width = 4.4, Height = 4.4, Fill = Brush(WingLight) }, -4.6, -0.6);
            Add(wings, new Ellipse { Width = 4.4, Height = 4.4, Fill = Brush(WingLight) }, 0.2, -0.6);
            var flap = new ScaleTransform(1, 1);
            wings.RenderTransform = flap;
            Add(fly, new Rectangle { Width = 1.6, Height = 8, RadiusX = 0.8, RadiusY = 0.8, Fill = Brush(Ink) }, -0.8, -5);
            var move = new TranslateTransform(18, 30);
            fly.RenderTransform = new TransformGroup { Children = { new ScaleTransform(1.5, 1.5), move } };
            c.Children.Add(fly);

            rig.Loop(flap, ScaleTransform.ScaleXProperty, ShibaRig.Keys(0.24, (0, 1), (0.5, 0.25), (1, 1)));
            const double loop = 7;
            rig.Loop(move, TranslateTransform.XProperty, ShibaRig.Keys(loop, (0, 18), (0.2, 8), (0.4, 22), (0.6, 32), (0.8, 12), (1, 18)));
            rig.Loop(move, TranslateTransform.YProperty, ShibaRig.Keys(loop, (0, 30), (0.2, 18), (0.4, 10), (0.6, 22), (0.8, 38), (1, 30)));
        }

        // ---------- shared parts ----------

        static Canvas Tail(Canvas c)
        {
            var tail = Group(c);
            Stroke(tail, "M166,52 C170,34 198,32 200,50 C202,64 182,68 181,56 C180,49 189,47 191,53", Coat, 10);
            Stroke(tail, "M187,41 C196,42 198,52 193,57", Cream, 3.2);
            return tail;
        }

        /// <summary>The head without its far ear (that's drawn separately so it can twitch).</summary>
        static void HeadShape(Canvas c)
        {
            Fill(c, "M84,80 C86,62 76,50 64,48 L58,30 L48,46 C38,50 31,57 27,63 C21,69 15,73 15,80 C15,86 21,90 32,90 L84,93 Z", Coat); // head
            Fill(c, "M57,37 L60,47 L52,46 Z", Cream);                                                 // inner ear
            Fill(c, "M30,62 C23,69 16,73 16,80 C16,86 22,89 32,89 L66,91 C64,80 54,71 42,67 C38,65 34,63 30,62 Z", Cream); // muzzle
            var brow = new Ellipse { Width = 6.4, Height = 4.4, Fill = Brush(Cream), RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new RotateTransform(-20) };
            Add(c, brow, 45 - 3.2, 57 - 2.2);                                                         // eyebrow dot
            Add(c, new Ellipse { Width = 5.8, Height = 5.8, Fill = Brush(Ink) }, 16.5 - 2.9, 79 - 2.9); // nose
        }

        /// <summary>The parts of a face that move: the open eye (for blinking) and the mouth (for yawning).</summary>
        sealed class FaceParts
        {
            public ScaleTransform Eye;
            public ScaleTransform Mouth;
        }

        static FaceParts Face(Canvas c, ShibaPose pose)
        {
            var parts = new FaceParts();
            switch (pose)
            {
                case ShibaPose.Asleep:
                    Stroke(c, "M35,65 Q40.5,70 46,64", Ink, 2.4);                                     // closed eye
                    break;
                case ShibaPose.Sleepy:
                    Stroke(c, "M35.5,65.5 Q40.5,63.5 46,65", Ink, 2.2);                                // heavy eyelid
                    Stroke(c, "M36.5,66 Q41,68.5 45.5,66", Ink, 1.6);
                    var mouth = Group(c);
                    Add(mouth, new Ellipse { Width = 7.2, Height = 5.6, Fill = Brush(Ink) }, 27 - 3.6, 85.5 - 2.8); // little yawn
                    Add(mouth, new Ellipse { Width = 4, Height = 2.2, Fill = Brush(Tongue) }, 27 - 2, 86.4 - 1.1);
                    parts.Mouth = new ScaleTransform(1, 1, 27, 84);
                    mouth.RenderTransform = parts.Mouth;
                    break;
                default:
                    var eye = Group(c);
                    Add(eye, new Ellipse { Width = 5.8, Height = 6.8, Fill = Brush(Ink) }, 41 - 2.9, 65 - 3.4); // open eye
                    Add(eye, new Ellipse { Width = 1.8, Height = 1.8, Fill = Brushes.White }, 42 - 0.9, 63.8 - 0.9);
                    parts.Eye = new ScaleTransform(1, 1, 41, 65);
                    eye.RenderTransform = parts.Eye;
                    Stroke(c, "M22,84 Q27,87 31,84", Ink, 1.8);                                       // smile
                    break;
            }
            return parts;
        }

        /// <summary>A quick blink every <paramref name="every"/> seconds.</summary>
        static void Blink(ShibaRig rig, FaceParts face, double every, double phase)
        {
            if (face.Eye == null) return;
            double close = 0.07 / every, open = 0.16 / every;
            rig.Loop(face.Eye, ScaleTransform.ScaleYProperty, ShibaRig.Keys(every,
                (0, 1), (1 - open - close, 1), (1 - open, 0.1), (1, 1)), phase);
        }

        // ---------- drawing helpers ----------

        public static SolidColorBrush Brush(Color c)
        {
            var b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        /// <summary>A new, size-less canvas used to group parts that move together. Added to <paramref name="parent"/> if given.</summary>
        static Canvas Group(Canvas parent)
        {
            var g = new Canvas();
            parent?.Children.Add(g);
            return g;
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
