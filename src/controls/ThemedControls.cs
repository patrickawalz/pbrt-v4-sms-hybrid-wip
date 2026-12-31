// (not in pbrt-v4) ThemedControls.cs
//
// The controls of magiview2 (a button, a toggle, a stepper, a segmented switch), each drawn by itself in the colours of DockTheme so that
// they are of the scheme of the program (light, Dark+, Light+): ThemedButton (standard, accent or quiet, with an icon of Segoe Fluent Icons
// and/or text), ThemedToggle, ThemedStepper (a number that is typed or stepped, with its unit) and ThemedSegments.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace controls
{
    public enum ThemedButtonStyle
    {
        Standard,
        Accent,
        Quiet
    }

    // ThemedFonts Definition
    public static class ThemedFonts
    {
        public static readonly FontFamily Text = new FontFamily("Segoe UI Variable Text, Segoe UI");
        public static readonly FontFamily Icons = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
        public static readonly FontFamily Mono = new FontFamily("Cascadia Mono, Consolas");
        public const double ControlHeight = 26;
        public const double ControlRadius = 4;
        public const double TextSize = 12;
    }

    // ThemedButton Definition
    public sealed class ThemedButton : Border
    {
        private readonly TextBlock iconBlock;
        private readonly TextBlock textBlock;
        private bool hover;
        private bool pressed;
        private bool selected;
        private ThemedButtonStyle style;
        private bool enabled = true;

        public event EventHandler Click;

        public ThemedButton(string icon, string text, ThemedButtonStyle style, double height = ThemedFonts.ControlHeight)
        {
            this.style = style;
            Height = height;
            CornerRadius = new CornerRadius(ThemedFonts.ControlRadius);
            BorderThickness = new Thickness(1);
            Cursor = Cursors.Hand;
            Focusable = false;
            StackPanel content = new StackPanel();
            content.Orientation = Orientation.Horizontal;
            content.HorizontalAlignment = HorizontalAlignment.Center;
            content.VerticalAlignment = VerticalAlignment.Center;
            iconBlock = new TextBlock();
            iconBlock.FontFamily = ThemedFonts.Icons;
            iconBlock.FontSize = 13;
            iconBlock.VerticalAlignment = VerticalAlignment.Center;
            iconBlock.Text = icon ?? "";
            iconBlock.Visibility = string.IsNullOrEmpty(icon) ? Visibility.Collapsed : Visibility.Visible;
            textBlock = new TextBlock();
            textBlock.FontFamily = ThemedFonts.Text;
            textBlock.FontSize = ThemedFonts.TextSize;
            textBlock.VerticalAlignment = VerticalAlignment.Center;
            textBlock.Text = text ?? "";
            textBlock.Margin = string.IsNullOrEmpty(icon) ? new Thickness(0) : new Thickness(8, 0, 0, 0);
            textBlock.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
            content.Children.Add(iconBlock);
            content.Children.Add(textBlock);
            Child = content;
            Padding = string.IsNullOrEmpty(text) ? new Thickness(0) : new Thickness(12, 0, 12, 0);
            if (string.IsNullOrEmpty(text))
            {
                Width = height;
            }
            MouseEnter += (object sender, MouseEventArgs e) => { hover = true; Paint(); };
            MouseLeave += (object sender, MouseEventArgs e) => { hover = false; pressed = false; Paint(); };
            MouseLeftButtonDown += (object sender, MouseButtonEventArgs e) =>
            {
                if (enabled)
                {
                    pressed = true;
                    CaptureMouse();
                    Paint();
                }
            };
            MouseLeftButtonUp += (object sender, MouseButtonEventArgs e) =>
            {
                bool fire = pressed && enabled && IsMouseOver;
                pressed = false;
                ReleaseMouseCapture();
                Paint();
                if (fire && Click != null)
                {
                    Click(this, EventArgs.Empty);
                }
            };
            Paint();
        }

        public bool Selected
        {
            get { return selected; }
            set { selected = value; Paint(); }
        }

        public bool Enabled
        {
            get { return enabled; }
            set { enabled = value; Cursor = value ? Cursors.Hand : Cursors.Arrow; Paint(); }
        }

        public string Icon
        {
            get { return iconBlock.Text; }
            set
            {
                iconBlock.Text = value ?? "";
                iconBlock.Visibility = string.IsNullOrEmpty(value) ? Visibility.Collapsed : Visibility.Visible;
            }
        }

        public string Label
        {
            get { return textBlock.Text; }
            set
            {
                textBlock.Text = value ?? "";
                textBlock.Visibility = string.IsNullOrEmpty(value) ? Visibility.Collapsed : Visibility.Visible;
            }
        }

        public ThemedButtonStyle Look
        {
            get { return style; }
            set { style = value; Paint(); }
        }

        private void Paint()
        {
            Brush foreground = DockTheme.Text;
            Brush fill = Brushes.Transparent;
            Brush stroke = Brushes.Transparent;
            if (style == ThemedButtonStyle.Accent)
            {
                Color accent = DockTheme.AccentColor;
                fill = DockTheme.Of(Color.FromArgb((byte)(pressed ? 200 : hover ? 230 : 255), accent.R, accent.G, accent.B));
                foreground = Brushes.White;
            }
            else if (style == ThemedButtonStyle.Standard)
            {
                fill = pressed ? DockTheme.ButtonPressed : (hover ? DockTheme.FieldFillHover : DockTheme.FieldFill);
                stroke = hover ? DockTheme.FieldEdgeHover : DockTheme.FieldEdge;
            }
            else
            {
                fill = selected ? DockTheme.Checked : (pressed ? DockTheme.ButtonPressed : (hover ? DockTheme.ButtonHover : Brushes.Transparent));
                if (selected)
                {
                    foreground = DockTheme.Accent;
                }
            }
            if (!enabled)
            {
                foreground = DockTheme.TextDim;
                if (style == ThemedButtonStyle.Accent)
                {
                    fill = DockTheme.FieldFill;
                }
            }
            Background = fill;
            BorderBrush = stroke;
            iconBlock.Foreground = foreground;
            textBlock.Foreground = foreground;
            Opacity = enabled ? 1 : 0.6;
        }
    }

    // ThemedToggle Definition
    public sealed class ThemedToggle : FrameworkElement
    {
        private bool isOn;
        private bool enabled = true;

        public event EventHandler Toggled;

        public ThemedToggle()
        {
            Width = 38;
            Height = 20;
            Cursor = Cursors.Hand;
        }

        public bool IsOn
        {
            get { return isOn; }
            set { isOn = value; InvalidateVisual(); }
        }

        public bool Enabled
        {
            get { return enabled; }
            set { enabled = value; Cursor = value ? Cursors.Hand : Cursors.Arrow; InvalidateVisual(); }
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonUp(e);
            if (!enabled)
            {
                return;
            }
            isOn = !isOn;
            InvalidateVisual();
            if (Toggled != null)
            {
                Toggled(this, EventArgs.Empty);
            }
        }

        protected override void OnRender(DrawingContext context)
        {
            Rect track = new Rect(0.5, 0.5, 37, 19);
            Brush fill = isOn ? DockTheme.Accent : Brushes.Transparent;
            Pen outline = isOn ? null : new Pen(DockTheme.TextDim, 1);
            context.PushOpacity(enabled ? 1 : 0.45);
            context.DrawRoundedRectangle(fill, outline, track, 10, 10);
            Brush knob = isOn ? Brushes.White : DockTheme.TextDim;
            double radius = isOn ? 6 : 5;
            context.DrawEllipse(knob, null, new Point(isOn ? 28 : 10, 10), radius, radius);
            context.Pop();
        }
    }

    // ThemedStepper Definition: a number that is typed (it is taken at Enter, or when the keys go elsewhere) or stepped by the buttons and the
    // wheel, with its unit at the right
    public sealed class ThemedStepper : Border
    {
        private readonly TextBox box;
        private readonly TextBlock unitText;
        private double number;
        private readonly double minimum;
        private double maximum;
        private readonly double step;
        private readonly string format;
        private readonly bool whole;

        public event EventHandler ValueChanged;

        public ThemedStepper(double minimum, double maximum, double value, double step, string unit = "", string format = "0.###", bool whole = false)
        {
            this.minimum = minimum;
            this.maximum = maximum;
            this.step = step;
            this.format = format;
            this.whole = whole;
            Height = ThemedFonts.ControlHeight;
            CornerRadius = new CornerRadius(ThemedFonts.ControlRadius);
            BorderThickness = new Thickness(1);
            BorderBrush = DockTheme.FieldEdge;
            Background = DockTheme.FieldFill;
            Grid grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
            ThemedButton minus = new ThemedButton("\uE949", null, ThemedButtonStyle.Quiet, ThemedFonts.ControlHeight - 2);
            ThemedButton plus = new ThemedButton("\uE948", null, ThemedButtonStyle.Quiet, ThemedFonts.ControlHeight - 2);
            minus.Width = 24;
            plus.Width = 24;
            minus.Click += (object sender, EventArgs e) => { Set(number - this.step); };
            plus.Click += (object sender, EventArgs e) => { Set(number + this.step); };
            box = new TextBox();
            box.Background = Brushes.Transparent;
            box.BorderThickness = new Thickness(0);
            box.Foreground = DockTheme.Text;
            box.CaretBrush = DockTheme.Text;
            box.FontFamily = ThemedFonts.Mono;
            box.FontSize = ThemedFonts.TextSize;
            box.TextAlignment = TextAlignment.Center;
            box.VerticalContentAlignment = VerticalAlignment.Center;
            box.Padding = new Thickness(0);
            box.Template = BareTemplate();
            box.KeyDown += (object sender, KeyEventArgs e) =>
            {
                if (e.Key == Key.Enter)
                {
                    Commit();
                    e.Handled = true;
                }
            };
            box.LostKeyboardFocus += (object sender, KeyboardFocusChangedEventArgs e) => { Commit(); };
            unitText = new TextBlock();
            unitText.Text = unit ?? "";
            unitText.FontFamily = ThemedFonts.Text;
            unitText.FontSize = 11;
            unitText.Foreground = DockTheme.TextDim;
            unitText.HorizontalAlignment = HorizontalAlignment.Right;
            unitText.VerticalAlignment = VerticalAlignment.Center;
            unitText.Margin = new Thickness(0, 0, 4, 0);
            unitText.IsHitTestVisible = false;
            Grid.SetColumn(box, 1);
            Grid.SetColumn(unitText, 1);
            Grid.SetColumn(plus, 2);
            grid.Children.Add(minus);
            grid.Children.Add(box);
            grid.Children.Add(unitText);
            grid.Children.Add(plus);
            Child = grid;
            MouseWheel += (object sender, MouseWheelEventArgs e) => { Set(number + (e.Delta > 0 ? this.step : -this.step)); };
            MouseEnter += (object sender, MouseEventArgs e) => { BorderBrush = DockTheme.FieldEdgeHover; };
            MouseLeave += (object sender, MouseEventArgs e) => { BorderBrush = box.IsKeyboardFocusWithin ? DockTheme.Accent : DockTheme.FieldEdge; };
            box.GotKeyboardFocus += (object sender, KeyboardFocusChangedEventArgs e) => { BorderBrush = DockTheme.Accent; };
            box.LostKeyboardFocus += (object sender, KeyboardFocusChangedEventArgs e) => { BorderBrush = DockTheme.FieldEdge; };
            Value = value;
        }

        public double Value
        {
            get { return number; }
            set
            {
                number = Math.Max(minimum, Math.Min(maximum, whole ? Math.Round(value) : value));
                box.Text = number.ToString(format, CultureInfo.InvariantCulture);
            }
        }

        public double Maximum
        {
            get { return maximum; }
            set { maximum = value; Value = number; }
        }

        public bool Enabled
        {
            get { return IsEnabled; }
            set { IsEnabled = value; Opacity = value ? 1 : 0.5; }
        }

        private void Commit()
        {
            double parsed;
            if (double.TryParse(box.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out parsed))
            {
                Set(parsed);
            }
            else
            {
                Value = number;
            }
        }

        private void Set(double value)
        {
            double before = number;
            Value = value;
            if (number != before && ValueChanged != null)
            {
                ValueChanged(this, EventArgs.Empty);
            }
        }

        // A box of text with nothing round it (the stepper draws its own frame)
        private static ControlTemplate BareTemplate()
        {
            FrameworkElementFactory host = new FrameworkElementFactory(typeof(ScrollViewer));
            host.Name = "PART_ContentHost";
            host.SetValue(Control.PaddingProperty, new Thickness(0));
            host.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
            ControlTemplate template = new ControlTemplate(typeof(TextBox));
            template.VisualTree = host;
            return template;
        }
    }

    // ThemedSegments Definition: a switch of one of a few names (the quiet buttons in a frame)
    public sealed class ThemedSegments : Border
    {
        private readonly List<ThemedButton> buttons = new List<ThemedButton>();
        private int selectedIndex;

        public event EventHandler SelectionChanged;

        public ThemedSegments(IEnumerable<string> names, int selected, double height = ThemedFonts.ControlHeight)
        {
            Height = height;
            CornerRadius = new CornerRadius(ThemedFonts.ControlRadius + 2);
            Background = DockTheme.FieldFill;
            BorderBrush = DockTheme.FieldEdge;
            BorderThickness = new Thickness(1);
            Padding = new Thickness(2);
            StackPanel row = new StackPanel();
            row.Orientation = Orientation.Horizontal;
            int index = 0;
            foreach (string name in names)
            {
                int captured = index;
                ThemedButton button = new ThemedButton(null, name, ThemedButtonStyle.Quiet, height - 6);
                button.Click += (object sender, EventArgs e) => { Select(captured, true); };
                buttons.Add(button);
                row.Children.Add(button);
                ++index;
            }
            Child = row;
            Select(selected, false);
        }

        public int SelectedIndex
        {
            get { return selectedIndex; }
            set { Select(value, false); }
        }

        public void SetEnabled(int index, bool enabled)
        {
            buttons[index].Enabled = enabled;
        }

        private void Select(int index, bool raise)
        {
            selectedIndex = index;
            for (int i = 0; i < buttons.Count; ++i)
            {
                buttons[i].Selected = i == index;
            }
            if (raise && SelectionChanged != null)
            {
                SelectionChanged(this, EventArgs.Empty);
            }
        }
    }
}
