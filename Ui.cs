using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Media;
using Shapes = System.Windows.Shapes;

namespace Switchboard
{
    /// <summary>SF Symbols-style line icon drawn on a 24×24 grid. Colour follows Foreground.</summary>
    public class Glyph : Decorator
    {
        public static readonly DependencyProperty DataProperty = DependencyProperty.Register(
            nameof(Data), typeof(Geometry), typeof(Glyph),
            new PropertyMetadata(null, (d, e) => ((Glyph)d).path.Data = (Geometry)e.NewValue));

        public static readonly DependencyProperty FilledProperty = DependencyProperty.Register(
            nameof(Filled), typeof(bool), typeof(Glyph),
            new PropertyMetadata(false, (d, e) => ((Glyph)d).UpdatePaint()));

        public static readonly DependencyProperty SizeProperty = DependencyProperty.Register(
            nameof(Size), typeof(double), typeof(Glyph),
            new PropertyMetadata(16.0, (d, e) => { var g = (Glyph)d; g.Width = g.Height = (double)e.NewValue; }));

        public static readonly DependencyProperty WeightProperty = DependencyProperty.Register(
            nameof(Weight), typeof(double), typeof(Glyph),
            new PropertyMetadata(2.0, (d, e) => ((Glyph)d).path.StrokeThickness = (double)e.NewValue));

        public Geometry Data { get => (Geometry)GetValue(DataProperty); set => SetValue(DataProperty, value); }
        public bool Filled { get => (bool)GetValue(FilledProperty); set => SetValue(FilledProperty, value); }
        public double Size { get => (double)GetValue(SizeProperty); set => SetValue(SizeProperty, value); }
        public double Weight { get => (double)GetValue(WeightProperty); set => SetValue(WeightProperty, value); }

        readonly Shapes.Path path = new Shapes.Path
        {
            StrokeThickness = 2,
            StrokeLineJoin = PenLineJoin.Round,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
        };

        public Glyph()
        {
            var canvas = new Canvas { Width = 24, Height = 24 };
            canvas.Children.Add(path);
            Child = new Viewbox { Child = canvas, Stretch = Stretch.Uniform };
            Width = Height = 16;
            SnapsToDevicePixels = false;
            UpdatePaint();
        }

        void UpdatePaint()
        {
            var b = new Binding { Path = new PropertyPath(TextElement.ForegroundProperty), RelativeSource = RelativeSource.Self };
            if (Filled)
            {
                path.ClearValue(Shapes.Shape.StrokeProperty);
                path.SetBinding(Shapes.Shape.FillProperty, b);
            }
            else
            {
                path.ClearValue(Shapes.Shape.FillProperty);
                path.SetBinding(Shapes.Shape.StrokeProperty, b);
            }
        }
    }

    /// <summary>Small builders so code-built screens match the XAML ones.</summary>
    internal static class Ui
    {
        public static Style Style(string key) => (Style)Application.Current.FindResource(key);

        public static TextBlock Text(string s, double size = 13, string brush = "Text.Primary", FontWeight? weight = null)
        {
            var t = new TextBlock { Text = s, FontSize = size, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
            t.SetResourceReference(TextBlock.ForegroundProperty, brush);
            if (weight.HasValue) t.FontWeight = weight.Value;
            return t;
        }

        public static Glyph Icon(string key, double size, bool filled = false, string brush = null)
        {
            var g = new Glyph { Data = (Geometry)Application.Current.FindResource(key), Size = size, Filled = filled };
            if (brush != null) g.SetResourceReference(TextElement.ForegroundProperty, brush);
            return g;
        }

        public static MenuItem Item(string header, Action click, bool isChecked = false, bool enabled = true)
        {
            var mi = new MenuItem { Header = header, IsChecked = isChecked, IsEnabled = enabled };
            mi.Click += (s, e) => click();
            return mi;
        }

        public static void ShowMenu(ContextMenu menu, UIElement target)
        {
            menu.PlacementTarget = target;
            menu.Placement = PlacementMode.Bottom;
            menu.IsOpen = true;
        }

        public static CheckBox Switch(bool value, Action<bool> changed)
        {
            var c = new CheckBox { Style = Style("Switch"), IsChecked = value, VerticalAlignment = VerticalAlignment.Center };
            c.Click += (s, e) => changed(c.IsChecked == true);
            return c;
        }

        /// <summary>A macOS pop-up button: shows the current choice, click for a menu of the others.</summary>
        public static Button Popup<T>(IList<(string Label, T Value)> options, T current, Action<T> changed)
        {
            var label = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
            var content = new StackPanel { Orientation = Orientation.Horizontal };
            content.Children.Add(label);
            var chevron = Icon("I.UpDown", 11);
            chevron.Margin = new Thickness(8, 0, 0, 0);
            chevron.SetResourceReference(TextElement.ForegroundProperty, "Text.Secondary");
            content.Children.Add(chevron);

            var b = new Button { Style = Style("SecondaryButton"), Content = content, MinWidth = 120, HorizontalContentAlignment = HorizontalAlignment.Left };
            T selected = current;

            void Sync()
            {
                label.Text = options.Count > 0 ? options[0].Label : "";
                foreach (var o in options)
                    if (EqualityComparer<T>.Default.Equals(o.Value, selected)) { label.Text = o.Label; break; }
            }
            Sync();

            b.Click += (s, e) =>
            {
                var menu = new ContextMenu();
                foreach (var o in options)
                {
                    var opt = o;
                    menu.Items.Add(Item(opt.Label, () => { selected = opt.Value; Sync(); changed(opt.Value); },
                        EqualityComparer<T>.Default.Equals(opt.Value, selected)));
                }
                ShowMenu(menu, b);
            };
            return b;
        }

        public static Button Pill(string text, Action click, bool primary = true)
        {
            var b = new Button { Style = Style(primary ? "PillButton" : "SecondaryButton"), Content = text };
            b.Click += (s, e) => click();
            return b;
        }

        public static Button IconButton(string iconKey, double size, string tooltip, Action click)
        {
            var b = new Button { Style = Style("IconButton"), Content = Icon(iconKey, size), ToolTip = tooltip };
            b.Click += (s, e) => click();
            return b;
        }

        public static Border Separator(double leftInset = 0)
        {
            var s = new Border { Height = 1, Margin = new Thickness(leftInset, 0, 0, 0), SnapsToDevicePixels = true };
            s.SetResourceReference(Border.BackgroundProperty, "Separator");
            return s;
        }

        /// <summary>Rounded-square app tile with a white glyph, like a macOS app icon.</summary>
        public static Border ColorTile(string iconKey, Color top, Color bottom, double size, double glyph)
        {
            var g = Icon(iconKey, glyph);
            g.SetValue(TextElement.ForegroundProperty, Brushes.White);
            return new Border
            {
                Width = size,
                Height = size,
                CornerRadius = new CornerRadius(size * 0.23),
                Background = new LinearGradientBrush(top, bottom, 90),
                Child = g,
            };
        }
    }
}
