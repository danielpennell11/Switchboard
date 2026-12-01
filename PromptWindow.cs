using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Switchboard
{
    /// <summary>Small sheet-style dialog with one or two text fields.</summary>
    internal sealed class PromptWindow : Window
    {
        readonly TextBox boxA;
        readonly TextBox boxB;

        PromptWindow(string title, string labelA, string valueA, string labelB, string valueB)
        {
            Title = title;
            Width = 380;
            SizeToContent = SizeToContent.Height;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            WindowStyle = WindowStyle.SingleBorderWindow;
            FontFamily = (System.Windows.Media.FontFamily)FindResource("UiFont");
            FontSize = 13;
            SetResourceReference(BackgroundProperty, "Window.Solid");
            SetResourceReference(ForegroundProperty, "Text.Primary");
            UseLayoutRounding = true;
            SourceInitialized += (s, e) => Glass.DarkTitleBar(this);

            var root = new StackPanel { Margin = new Thickness(22, 18, 22, 18) };
            root.Children.Add(Ui.Text(title, 15, weight: FontWeights.SemiBold));

            boxA = Field(root, labelA, valueA);
            if (labelB != null) boxB = Field(root, labelB, valueB);

            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 20, 0, 0) };
            var cancel = Ui.Pill("Cancel", () => { DialogResult = false; }, primary: false);
            cancel.IsCancel = true;
            cancel.MinWidth = 80;
            var ok = Ui.Pill("OK", () => { DialogResult = true; });
            ok.IsDefault = true;
            ok.MinWidth = 80;
            ok.Margin = new Thickness(8, 0, 0, 0);
            buttons.Children.Add(cancel);
            buttons.Children.Add(ok);
            root.Children.Add(buttons);

            Content = root;
            Loaded += (s, e) =>
            {
                boxA.Focus();
                boxA.SelectAll();
                if (boxA.Text == "https://") boxA.CaretIndex = boxA.Text.Length;
            };
        }

        static TextBox Field(Panel parent, string label, string value)
        {
            var l = Ui.Text(label, 12, "Text.Secondary");
            l.Margin = new Thickness(0, 14, 0, 5);
            parent.Children.Add(l);
            var tb = new TextBox { Text = value ?? "" };
            parent.Children.Add(tb);
            return tb;
        }

        public static (string A, string B)? Ask(Window owner, string title, string labelA, string valueA, string labelB = null, string valueB = null)
        {
            var w = new PromptWindow(title, labelA, valueA, labelB, valueB);
            if (owner != null && owner.IsVisible)
            {
                w.Owner = owner;
                w.Topmost = owner.Topmost;
                w.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            }
            else
            {
                w.WindowStartupLocation = WindowStartupLocation.CenterScreen;
                w.Topmost = true;
            }
            return w.ShowDialog() == true ? (w.boxA.Text, w.boxB?.Text ?? "") : ((string, string)?)null;
        }
    }
}
