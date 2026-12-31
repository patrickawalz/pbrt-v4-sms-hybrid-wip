// (not in pbrt-v4) magiview3/ExposurePanel.cs
//
// The Exposure panel: how the image is shown, which is not how it is rendered. The exposure, the temperature and the gain of the three
// colours are those of the Global section of the Light Groups panel (the window keeps the two the same, so a change in one is a change
// in the other); the panel is there also for a scene that has no light groups. The white point, the marks of the pixels that are
// clipped or crushed and the numbers of the image only change the picture on the screen: the render is not touched.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using controls;
using ImageEffect = pbrt.ImageEffect;
using EffectValues = pbrt.EffectValues;
using EffectRegistry = pbrt.EffectRegistry;

namespace magiview3
{
    // ExposurePanel Definition
    public sealed class ExposurePanel : ScrollViewer
    {
        // ExposurePanel Public Methods
        public ExposurePanel()
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Hidden;
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            Background = Brushes.Transparent;
            StackPanel panel = new StackPanel();
            Content = panel;
            // The name of the window with the menu of three dots at its right, as the Noise Aware window has
            TextBlock title;
            panel.Children.Add(PanelKit.Header("Exposure", out title, MakeMenu));

            // The exposure, with the buttons that move it by a stop, ask for the exposure that puts the mean at middle grey, and put the settings back
            StackPanel exposureBox = new StackPanel();
            link = MakeLink();
            link.Visibility = Visibility.Collapsed;
            exposureBox.Children.Add(link);
            exposureRow = MakeRow("exposure (EV)", -6, 6, 0, null, "G3");
            exposureBox.Children.Add(exposureRow.row);
            WrapPanel buttons = new WrapPanel();
            buttons.Margin = new Thickness(0, 8, 0, 0);
            buttons.Children.Add(MakeButton("-1 EV", "One stop darker", (object sender, EventArgs e) => { exposureRow.slider.Value = Math.Max(-6, exposureRow.slider.Value - 1); }));
            buttons.Children.Add(MakeButton("+1 EV", "One stop brighter", (object sender, EventArgs e) => { exposureRow.slider.Value = Math.Min(6, exposureRow.slider.Value + 1); }));
            buttons.Children.Add(MakeButton("Auto", "The exposure that puts the mean of the image at middle grey", (object sender, EventArgs e) =>
            {
                if (AutoRequested != null)
                {
                    AutoRequested(this, EventArgs.Empty);
                }
            }));
            buttons.Children.Add(MakeButton("Reset", "Every setting back to its default", (object sender, EventArgs e) => { ResetAll(); }));
            exposureBox.Children.Add(buttons);
            panel.Children.Add(Section(exposureBox));

            // The view transform: a tone map or a film look of the image pipeline, run on the colour as it is shown (after the exposure, the gain and the
            // white point), in place of the sRGB curve alone
            StackPanel transformBox = new StackPanel();
            transformBox.Children.Add(Heading("View transform"));
            viewChoice = new ChoiceBox();
            viewChoice.HorizontalAlignment = HorizontalAlignment.Stretch;
            viewChoice.Items.Add("None (sRGB)");
            foreach (string[] entry in ViewTransformNames)
            {
                ImageEffect effect = EffectRegistry.Find(entry[0], entry[1]);
                if (effect != null)
                {
                    viewEffects.Add(effect);
                    viewChoice.Items.Add(effect.Source + ": " + effect.Name);
                }
            }
            viewChoice.SelectedIndex = 0;
            viewChoice.ToolTip = "The tone maps of SuperLuxCore and LuxRender, the views and film looks of Blender, and the camera responses, as the picture is shown";
            viewChoice.SelectionChanged += OnViewTransformChosen;
            transformBox.Children.Add(viewChoice);
            viewParameters = new StackPanel();
            transformBox.Children.Add(viewParameters);
            panel.Children.Add(Section(transformBox));

            // The temperature and the gain of the colours
            StackPanel gainBox = new StackPanel();
            gainBox.Children.Add(Heading("White balance and gain"));
            temperatureRow = MakeRow("temperature (K)", 0, 12000, 0, LightGroupsPanel.TemperatureBar(), "G4");
            temperatureRow.row.ToolTip = "Colour temperature of a black body (below 1000 K: none)";
            redRow = MakeRow("red", 0, 2, 1, ColourSlider.Between(Colors.Black, Color.FromRgb(255, 0, 0)), "G4");
            greenRow = MakeRow("green", 0, 2, 1, ColourSlider.Between(Colors.Black, Color.FromRgb(0, 255, 0)), "G4");
            blueRow = MakeRow("blue", 0, 2, 1, ColourSlider.Between(Colors.Black, Color.FromRgb(0, 0, 255)), "G4");
            gainBox.Children.Add(temperatureRow.row);
            gainBox.Children.Add(redRow.row);
            gainBox.Children.Add(greenRow.row);
            gainBox.Children.Add(blueRow.row);
            panel.Children.Add(Section(gainBox));

            // How the picture is shown: the white point, the marks and the numbers of the image
            StackPanel displayBox = new StackPanel();
            displayBox.Children.Add(Heading("Display"));
            whitePointRow = MakeRow("white point", 0.1, 8, 1, null, "G3");
            displayBox.Children.Add(whitePointRow.row);
            highlights = PanelKit.Check("Mark clipped highlights", false);
            shadows = PanelKit.Check("Mark crushed shadows", false);
            highlights.Checked += OnMarkChanged;
            highlights.Unchecked += OnMarkChanged;
            shadows.Checked += OnMarkChanged;
            shadows.Unchecked += OnMarkChanged;
            displayBox.Children.Add(highlights);
            displayBox.Children.Add(shadows);
            // (one element painted by one brush with a hard step at each patch: separate elements side by side leave seams where
            // their edges fall between pixels, which shows when the panel is at another offset, as in its auto-hide flyout)
            patches = new Border();
            patches.Height = 22;
            patches.SnapsToDevicePixels = true;
            // (a Border does not clip its child to its rounded corners: the patches are clipped to the same rounding, so they fill the frame)
            patches.SizeChanged += OnPatchesSizeChanged;
            patches.ToolTip = "Tones from five stops below middle grey to six above it, as they are shown now; red is clipped";
            Border strip = new Border();
            strip.BorderBrush = DockTheme.CardLine;
            strip.BorderThickness = new Thickness(1);
            strip.CornerRadius = new CornerRadius(PatchCornerRadius + 1);
            strip.SnapsToDevicePixels = true;
            strip.Child = patches;
            strip.Margin = new Thickness(0, 6, 0, 0);
            displayBox.Children.Add(strip);
            Grid numbers = new Grid();
            numbers.Margin = new Thickness(0, 8, 0, 0);
            numbers.ColumnDefinitions.Add(new ColumnDefinition());
            numbers.ColumnDefinitions.Add(new ColumnDefinition());
            meanText = MakeNumber("mean", numbers, 0);
            clippedText = MakeNumber("clipped", numbers, 1);
            displayBox.Children.Add(numbers);
            Border last = Section(displayBox);
            last.BorderThickness = new Thickness(0);
            panel.Children.Add(last);

            patchesReady = true;
            SetStatistics(double.NaN, double.NaN);
            ShowPatches();
        }

        // Raised when something that is shown has changed (the picture is shown again, not rendered again)
        public event EventHandler ViewChanged;

        // Raised by the Auto button: the window knows the image, and sets the exposure
        public event EventHandler AutoRequested;

        // Raised by the entry of the menu that copies the settings to every render
        public event EventHandler ApplyToAllTabsRequested;

        // Whether there is another render to copy them to (the entry is dimmed if not)
        public Func<bool> CanApplyToAllTabs { get; set; }

        // The exposure, the temperature, the red, the green and the blue, as those of the Global section of the Light Groups panel; setting
        // them is not a change that is raised
        public double[] ViewSettings
        {
            get { return new double[] { exposureRow.slider.Value, temperatureRow.slider.Value, redRow.slider.Value, greenRow.slider.Value, blueRow.slider.Value }; }
            set
            {
                double[] settings = value ?? new double[] { 0, 0, 1, 1, 1 };
                settingView = true;
                try
                {
                    exposureRow.slider.Value = settings[0];
                    temperatureRow.slider.Value = settings[1];
                    redRow.slider.Value = settings[2];
                    greenRow.slider.Value = settings[3];
                    blueRow.slider.Value = settings[4];
                }
                finally
                {
                    settingView = false;
                }
                ShowPatches();
            }
        }

        // The exposure in stops (what Auto sets)
        public double Exposure
        {
            get { return exposureRow.slider.Value; }
            set { exposureRow.slider.Value = Math.Max(-6, Math.Min(6, value)); }
        }

        // What the linear values are divided by before they are shown: a value at the white point is white
        public double WhitePoint
        {
            get { return whitePointRow.slider.Value; }
        }

        public bool MarkHighlights
        {
            get { return highlights.IsChecked == true; }
        }

        public bool MarkShadows
        {
            get { return shadows.IsChecked == true; }
        }

        // The effect of the image pipeline that the picture is shown through (null: the sRGB curve alone), and its parameters
        public ImageEffect ViewEffect
        {
            get { return viewChoice.SelectedIndex > 0 ? viewEffects[viewChoice.SelectedIndex - 1] : null; }
        }

        public EffectValues ViewValues
        {
            get { return viewValues; }
        }

        // The exposure of the Global section of the Light Groups panel, which is the same value, goes with it
        public void ResetExposure()
        {
            exposureRow.slider.Value = 0;
        }

        public void ResetGain()
        {
            temperatureRow.slider.Value = 0;
            redRow.slider.Value = 1;
            greenRow.slider.Value = 1;
            blueRow.slider.Value = 1;
        }

        public void ResetDisplay()
        {
            viewChoice.SelectedIndex = 0;
            whitePointRow.slider.Value = 1;
            highlights.IsChecked = false;
            shadows.IsChecked = false;
        }

        public void ResetAll()
        {
            ResetExposure();
            ResetGain();
            ResetDisplay();
        }

        // The note that the exposure is that of the Global section of the Light Groups panel, shown while the render has light groups
        public void SetLinked(bool linked)
        {
            link.Visibility = linked ? Visibility.Visible : Visibility.Collapsed;
        }

        // The mean luminance of the image as it is shown, and the fraction of its pixels that are clipped (NaN: there is no image, or it is not a colour)
        public void SetStatistics(double mean, double clipped)
        {
            meanText.Text = double.IsNaN(mean) ? "-" : mean.ToString("0.00", CultureInfo.InvariantCulture);
            clippedText.Text = double.IsNaN(clipped) ? "-" : (100 * clipped).ToString("0.0", CultureInfo.InvariantCulture) + "%";
        }

        // ExposurePanel Private Methods

        // The menu of the dots: what is put back, and the copy of the settings to every render
        private ContextMenu MakeMenu()
        {
            ContextMenu menu = ThemedMenu.Create();
            menu.Items.Add(ThemedMenu.Entry("Reset _exposure", Icons.Exposure, "", true, ResetExposure));
            menu.Items.Add(ThemedMenu.Entry("Reset _white balance and gain", Icons.Light, "", true, ResetGain));
            menu.Items.Add(ThemedMenu.Entry("Reset _display options", Icons.Eye, "", true, ResetDisplay));
            menu.Items.Add(ThemedMenu.Line());
            menu.Items.Add(ThemedMenu.Entry("Reset _all", Icons.Reset, "Ctrl+Shift+R", true, ResetAll));
            menu.Items.Add(ThemedMenu.Line());
            bool others = CanApplyToAllTabs != null && CanApplyToAllTabs();
            menu.Items.Add(ThemedMenu.Entry("Apply to all render _tabs", Icons.Copy, "", others, () =>
            {
                if (ApplyToAllTabsRequested != null)
                {
                    ApplyToAllTabsRequested(this, EventArgs.Empty);
                }
            }));
            return menu;
        }
        private Border MakeLink()
        {
            Border badge = new Border();
            Color accent = DockTheme.AccentColor;
            badge.Background = new SolidColorBrush(Color.FromArgb(0x26, accent.R, accent.G, accent.B));
            badge.CornerRadius = new CornerRadius(4);
            badge.Padding = new Thickness(8, 5, 8, 5);
            badge.Margin = new Thickness(0, 0, 0, 8);
            TextBlock text = new TextBlock();
            text.Text = "Linked to Light Groups, Global";
            text.FontSize = 12;
            text.Foreground = DockTheme.Accent;
            badge.Child = text;
            return badge;
        }

        private static Border Section(UIElement content)
        {
            Border section = new Border();
            section.BorderBrush = DockTheme.CardLine;
            section.BorderThickness = new Thickness(0, 0, 0, 1);
            section.Padding = new Thickness(6, 8, 6, 12);
            section.Child = content;
            return section;
        }

        private static TextBlock Heading(string text)
        {
            TextBlock heading = new TextBlock();
            heading.Text = text;
            heading.FontWeight = FontWeights.SemiBold;
            heading.Foreground = DockTheme.Text;
            heading.Margin = new Thickness(0, 0, 0, 4);
            return heading;
        }

        private static ThemedButton MakeButton(string text, string toolTip, EventHandler click)
        {
            ThemedButton button = new ThemedButton("", text, ThemedButtonStyle.Standard, 24);
            button.Padding = new Thickness(9, 0, 9, 0);
            button.Margin = new Thickness(0, 0, 6, 4);
            button.ToolTip = toolTip;
            button.Click += click;
            return button;
        }

        private TextBlock MakeNumber(string name, Grid grid, int column)
        {
            Border box = new Border();
            box.Background = DockTheme.FieldFill;
            box.BorderBrush = DockTheme.FieldEdge;
            box.BorderThickness = new Thickness(1);
            box.CornerRadius = new CornerRadius(4);
            box.Padding = new Thickness(8, 4, 8, 4);
            box.Margin = new Thickness(column == 0 ? 0 : 3, 0, column == 0 ? 3 : 0, 0);
            StackPanel stack = new StackPanel();
            TextBlock caption = new TextBlock();
            caption.Text = name;
            caption.FontSize = 11;
            caption.Foreground = DockTheme.TextDim;
            TextBlock value = new TextBlock();
            value.Foreground = DockTheme.Text;
            value.FontWeight = FontWeights.Medium;
            stack.Children.Add(caption);
            stack.Children.Add(value);
            box.Child = stack;
            Grid.SetColumn(box, column);
            grid.Children.Add(box);
            return value;
        }

        // A view transform is chosen: the controls of its parameters are made, and the picture is shown again
        private void OnViewTransformChosen(object sender, SelectionChangedEventArgs e)
        {
            viewParameters.Children.Clear();
            ImageEffect effect = ViewEffect;
            if (effect != null)
            {
                viewValues = effect.DefaultValues();
                viewParameters.Children.Add(EffectParameterEditor.Build(effect, viewValues, RaiseViewChanged));
            }
            else
            {
                viewValues = null;
            }
            RaiseViewChanged();
        }

        private void OnMarkChanged(object sender, RoutedEventArgs e)
        {
            ShowPatches();
            RaiseViewChanged();
        }

        // The row of a slider, as it is in the Light Groups panel: the name, the slider and its number
        private SliderRow MakeRow(string name, double minimum, double maximum, double value, Brush bar, string format)
        {
            SliderRow result = new SliderRow();
            DockPanel line = new DockPanel();
            line.Margin = new Thickness(0, 4, 0, 0);
            TextBlock label = new TextBlock();
            label.Text = char.ToUpperInvariant(name[0]) + name.Substring(1);
            label.Width = 120;
            label.Foreground = DockTheme.TextDim;
            DockPanel.SetDock(label, Dock.Left);
            line.Children.Add(label);
            TextBlock number = new TextBlock();
            number.Text = value.ToString(format, CultureInfo.InvariantCulture);
            number.Width = 40;
            number.TextAlignment = TextAlignment.Right;
            number.Foreground = DockTheme.Text;
            DockPanel.SetDock(number, Dock.Right);
            line.Children.Add(number);
            Slider slider = bar == null ? ThemedSlider.Create(minimum, maximum, value) : new ColourSlider(bar);
            slider.Minimum = minimum;
            slider.Maximum = maximum;
            slider.Value = value;
            slider.ValueChanged += (object sender, RoutedPropertyChangedEventArgs<double> e) =>
            {
                number.Text = e.NewValue.ToString(format, CultureInfo.InvariantCulture);
                ShowPatches();
                RaiseViewChanged();
            };
            slider.Margin = new Thickness(0, 0, -4, 0);
            line.Children.Add(slider);
            result.row = line;
            result.slider = slider;
            return result;
        }

        private void RaiseViewChanged()
        {
            if (!settingView && ViewChanged != null)
            {
                ViewChanged(this, EventArgs.Empty);
            }
        }

        // The patches are clipped to the inside of the rounded frame of the strip
        private void OnPatchesSizeChanged(object sender, SizeChangedEventArgs e)
        {
            patches.Clip = new RectangleGeometry(new Rect(0, 0, patches.ActualWidth, patches.ActualHeight), PatchCornerRadius, PatchCornerRadius);
        }

        // The patches of the strip: a tone of the scene for each, as it is shown with the exposure and the white point that there are
        private void ShowPatches()
        {
            if (!patchesReady || whitePointRow == null)
            {
                return;
            }
            double scale = Math.Pow(2, exposureRow.slider.Value) / whitePointRow.slider.Value;
            LinearGradientBrush brush = new LinearGradientBrush();
            brush.StartPoint = new Point(0, 0);
            brush.EndPoint = new Point(1, 0);
            for (int i = 0; i < PatchCount; ++i)
            {
                double linear = 0.18 * Math.Pow(2, i - 5) * scale;
                Color tone;
                if (linear >= 1)
                {
                    tone = Color.FromRgb(0xe2, 0x4b, 0x4a);
                }
                else
                {
                    double encoded = linear <= 0.0031308 ? 12.92 * linear : 1.055 * Math.Pow(linear, 1 / 2.4) - 0.055;
                    byte grey = (byte)Math.Max(0, Math.Min(255, Math.Round(255 * encoded)));
                    tone = Color.FromRgb(grey, grey, grey);
                }
                // (two stops of the same colour at the ends of the patch: the colour steps at the edge and does not blend)
                brush.GradientStops.Add(new GradientStop(tone, (double)i / PatchCount));
                brush.GradientStops.Add(new GradientStop(tone, (double)(i + 1) / PatchCount));
            }
            patches.Background = brush;
        }

        // ExposurePanel Private Types
        private sealed class SliderRow
        {
            public DockPanel row;
            public Slider slider;
        }

        // ExposurePanel Private Members
        private const int PatchCount = 12;
        private const double PatchCornerRadius = 3;
        private readonly Border link;
        private readonly SliderRow exposureRow, temperatureRow, redRow, greenRow, blueRow, whitePointRow;
        private readonly CheckBox highlights, shadows;
        private readonly Border patches;
        private readonly bool patchesReady;
        private readonly TextBlock meanText, clippedText;
        private bool settingView;
        private ChoiceBox viewChoice;
        private StackPanel viewParameters;
        private EffectValues viewValues;
        private readonly List<ImageEffect> viewEffects = new List<ImageEffect>();
        // (the tone maps, the views and looks, and the camera responses of the pipeline's effects: the others change the picture in ways that the
        // Pipeline panel is for)
        private static readonly string[][] ViewTransformNames = new string[][]
        {
            new string[] { "Blender", "view transform" },
            new string[] { "Blender", "film response look" },
            new string[] { "SuperLuxCore", "TONEMAP_AUTOLINEAR" },
            new string[] { "SuperLuxCore", "TONEMAP_REINHARD02" },
            new string[] { "SuperLuxCore", "CAMERA_RESPONSE" },
            new string[] { "LuxRender", "linear" },
            new string[] { "LuxRender", "autolinear" },
            new string[] { "LuxRender", "maxwhite" },
            new string[] { "LuxRender", "nonlinear" },
            new string[] { "LuxRender", "reinhard" },
            new string[] { "LuxRender", "contrast" },
            new string[] { "LuxRender", "falsecolors" },
            new string[] { "LuxRender", "camera response" },
        };
    }
}
