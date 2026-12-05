using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace Switchboard
{
    /// <summary>
    /// The sleeping Shiba (see <see cref="ShibaArt"/>) for the goodnight screen, with a small moon.
    /// While <see cref="StartZs"/> is running it breathes and its z's drift up and away from its head.
    /// </summary>
    internal sealed class SleepingShiba : Viewbox
    {
        const double ZCycleSeconds = 2.1;   // one z's trip from the head until it fades away
        const int ZCount = 3;               // z's in the air at once, evenly staggered

        readonly List<(TextBlock Z, ScaleTransform Scale, TranslateTransform Move)> zs = new();
        readonly List<AnimationClock> clocks = new();
        readonly ShibaRig rig;

        public SleepingShiba(double width)
        {
            rig = ShibaArt.Build(ShibaPose.Asleep);   // breathing, a dreamy ear twitch
            var c = rig.Stage;

            var zBrush = ShibaArt.Brush(Color.FromArgb(0xD0, 0xFF, 0xFF, 0xFF));
            for (int i = 0; i < ZCount; i++) AddZ(c, zBrush);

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

            Width = width;
            Height = width * 120 / 220;
            Child = c;
            Effect = new DropShadowEffect { Color = Color.FromRgb(0xFF, 0xBE, 0x78), BlurRadius = 34, ShadowDepth = 0, Opacity = 0.45 };
        }

        /// <summary>Starts the z's floating. Already spread out, so there's movement from the first frame.</summary>
        public void StartZs()
        {
            StopZs();
            rig.Start();
            var cycle = TimeSpan.FromSeconds(ZCycleSeconds);
            for (int i = 0; i < zs.Count; i++)
            {
                var (z, scale, move) = zs[i];
                var phase = TimeSpan.FromSeconds(ZCycleSeconds * i / zs.Count);
                var ease = new SineEase { EasingMode = EasingMode.EaseOut };

                // Up and to the right, away from his head, with a slight sideways sway.
                Run(move, TranslateTransform.XProperty, Keys(cycle, (0, 0), (0.35, 12), (0.7, 22), (1, 36)), phase);
                Run(move, TranslateTransform.YProperty, new DoubleAnimation(0, -42, cycle) { EasingFunction = ease }, phase);
                Run(scale, ScaleTransform.ScaleXProperty, new DoubleAnimation(0.55, 1.35, cycle), phase);
                Run(scale, ScaleTransform.ScaleYProperty, new DoubleAnimation(0.55, 1.35, cycle), phase);
                Run(z, OpacityProperty, Keys(cycle, (0, 0), (0.18, 1), (0.6, 0.85), (1, 0)), phase);
            }
        }

        /// <summary>Stops the z's so nothing animates while the goodnight screen is hidden.</summary>
        public void StopZs()
        {
            rig.Stop();
            foreach (var clock in clocks) clock.Controller?.Stop();
            clocks.Clear();
            foreach (var (z, scale, move) in zs)
            {
                z.ApplyAnimationClock(OpacityProperty, null);
                scale.ApplyAnimationClock(ScaleTransform.ScaleXProperty, null);
                scale.ApplyAnimationClock(ScaleTransform.ScaleYProperty, null);
                move.ApplyAnimationClock(TranslateTransform.XProperty, null);
                move.ApplyAnimationClock(TranslateTransform.YProperty, null);
                z.Opacity = 0;
            }
        }

        void Run(IAnimatable target, DependencyProperty property, AnimationTimeline anim, TimeSpan phase)
        {
            anim.RepeatBehavior = RepeatBehavior.Forever;
            var clock = anim.CreateClock();
            target.ApplyAnimationClock(property, clock);
            clock.Controller.Seek(phase, TimeSeekOrigin.BeginTime);
            clocks.Add(clock);
        }

        static DoubleAnimationUsingKeyFrames Keys(TimeSpan cycle, params (double At, double Value)[] keys)
        {
            var a = new DoubleAnimationUsingKeyFrames { Duration = cycle };
            foreach (var (at, value) in keys)
                a.KeyFrames.Add(new SplineDoubleKeyFrame(value, KeyTime.FromPercent(at), new KeySpline(0.4, 0, 0.6, 1)));
            return a;
        }

        void AddZ(Canvas c, Brush brush)
        {
            const double size = 14;
            var scale = new ScaleTransform(0.55, 0.55);
            var move = new TranslateTransform();
            var t = new TextBlock
            {
                Text = "z",
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = size,
                FontWeight = FontWeights.SemiBold,
                Foreground = brush,
                Opacity = 0,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = new TransformGroup { Children = { scale, move } },
            };
            // Starts just above and behind his head.
            Canvas.SetLeft(t, 74);
            Canvas.SetTop(t, 30);
            c.Children.Add(t);
            zs.Add((t, scale, move));
        }
    }
}
