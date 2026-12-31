// (not in pbrt-v4) magiview3/OidnPanel.cs
//
// The Denoise panel: Open Image Denoise (the C# port in src/oidn) on the image that the render has made so far. The button takes the colour
// of the image, and its albedo and normal where the render has them, and makes the denoised image as a layer of the Layers panel. The render
// need not stop: what is denoised is a copy of the image as it was when the button was pressed. The panel only holds the settings and shows
// the progress; the window does the work (OnDenoiseRequested).

using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using controls;

namespace magiview3
{
    // OidnPanel Definition
    public sealed class OidnPanel : ScrollViewer
    {
        // OidnPanel Public Methods
        public OidnPanel()
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Hidden;
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            Background = Brushes.Transparent;
            StackPanel panel = new StackPanel();
            Content = panel;
            TextBlock title;
            panel.Children.Add(PanelKit.Header("Denoise", out title, MakeMenu));

            // The method
            StackPanel methodBox = new StackPanel();
            methodBox.Children.Add(Heading("Method"));
            method = new ChoiceBox();
            method.Items.Add("Open Image Denoise");
            method.Items.Add("Statistical, StatER (2025)");
            method.Items.Add("Statistical, StatMC (2024)");
            method.Items.Add("Open Image Denoise + StatER");
            method.SelectedIndex = 0;
            method.HorizontalAlignment = HorizontalAlignment.Left;
            method.ToolTip = "Open Image Denoise: a trained network. StatER and StatMC: statistical tests on the samples of each pixel and its neighbours (nothing is trained); " +
                             "they need the moments of the samples (the \"stat_moments\" layers, which a render has by default). Open Image Denoise + StatER: the denoised image of " +
                             "Open Image Denoise guides the weights, and the result is an average of the noisy pixels that pass the statistical tests (it converges to the render)";
            methodBox.Children.Add(method);
            panel.Children.Add(Section(methodBox));

            // What is denoised, and with what quality
            StackPanel settingsBox = new StackPanel();
            settingsBox.Children.Add(Heading("Open Image Denoise"));
            settingsBox.Children.Add(PanelKit.Caption("The image as it is now is denoised to the Denoised layer of the Layers panel."));

            TextBlock qualityCaption = PanelKit.Caption("Quality");
            qualityCaption.Margin = new Thickness(0, 8, 0, 2);
            settingsBox.Children.Add(qualityCaption);
            quality = new ChoiceBox();
            quality.Items.Add("High");
            quality.Items.Add("Balanced");
            quality.Items.Add("Fast");
            quality.SelectedIndex = 0;
            quality.HorizontalAlignment = HorizontalAlignment.Left;
            quality.ToolTip = "High: the largest network the filter has; Balanced: the standard one; Fast: the small one";
            settingsBox.Children.Add(quality);

            hdr = PanelKit.Check("High dynamic range", true);
            hdr.ToolTip = "The colour is radiance (unbounded): leave on for a render; turn off for an image that is 0 to 1";
            settingsBox.Children.Add(hdr);
            useAlbedo = PanelKit.Check("Use the albedo layer", true);
            useAlbedo.ToolTip = useAlbedoTip = "Where the render has an albedo output, it guides the filter";
            settingsBox.Children.Add(useAlbedo);
            useNormal = PanelKit.Check("Use the normal layer", true);
            useNormal.ToolTip = useNormalTip = "Where the render has a normal output (with the albedo), it guides the filter";
            settingsBox.Children.Add(useNormal);
            cleanAux = PanelKit.Check("Albedo and normal are noise free", false);
            cleanAux.ToolTip = "The auxiliary images were rendered with many samples (the filter has a model for such, which keeps more detail)";
            settingsBox.Children.Add(cleanAux);

            // Progressive denoising: the denoised image mixed with the render by an error estimate, so the result converges
            progressive = PanelKit.Check("Progressive", false);
            progressive.ToolTip = progressiveTip = "Mixes the denoised image with the render per pixel, from an estimate of the error of each (Firmino, Frisvad, Jensen 2022): " +
                                  "detail that the filter blurs comes back as samples are added, and the result converges to the render. " +
                                  "Needs the albedo and normal layers and a render with per pixel variance (not mlt). Takes several times as long as the filter alone";
            settingsBox.Children.Add(progressive);
            useAlbedo.Checked += (object sender, RoutedEventArgs e) => UpdateProgressiveAvailability();
            useAlbedo.Unchecked += (object sender, RoutedEventArgs e) => UpdateProgressiveAvailability();
            useNormal.Checked += (object sender, RoutedEventArgs e) => UpdateProgressiveAvailability();
            useNormal.Unchecked += (object sender, RoutedEventArgs e) => UpdateProgressiveAvailability();
            errorCaption = PanelKit.Caption("Error estimate");
            errorCaption.Margin = new Thickness(0, 8, 0, 2);
            settingsBox.Children.Add(errorCaption);
            errorSamples = new ChoiceBox();
            errorSamples.Items.Add("Accurate (4 filter runs)");
            errorSamples.Items.Add("Fast (1 filter run)");
            errorSamples.SelectedIndex = 0;
            errorSamples.HorizontalAlignment = HorizontalAlignment.Left;
            errorSamples.ToolTip = "How many extra runs of the filter the estimate of the error of the denoised image uses: 4 is the accurate one, 1 is four times faster and noisier";
            settingsBox.Children.Add(errorSamples);
            oidnSection = Section(settingsBox);
            panel.Children.Add(oidnSection);

            // The statistical methods
            StackPanel statBox = new StackPanel();
            statBox.Children.Add(Heading("Statistical denoising"));
            statCaption = PanelKit.Caption("Pixels whose samples pass the tests of the variance and of the mean are averaged; the others are left out (no network, no training).");
            statBox.Children.Add(statCaption);
            TextBlock radiusCaption = PanelKit.Caption("Window radius");
            radiusCaption.Margin = new Thickness(0, 8, 0, 2);
            statBox.Children.Add(radiusCaption);
            statRadius = new ChoiceBox();
            statRadius.Items.Add("20 pixels (the papers')");
            statRadius.Items.Add("10 pixels (fast)");
            statRadius.Items.Add("30 pixels");
            statRadius.SelectedIndex = 0;
            statRadius.HorizontalAlignment = HorizontalAlignment.Left;
            statRadius.ToolTip = "The half width of the window that the neighbours are taken from. The time grows with its square";
            statBox.Children.Add(statRadius);
            TextBlock guideCaption = PanelKit.Caption("Guide strength");
            guideCaption.Margin = new Thickness(0, 8, 0, 2);
            statBox.Children.Add(guideCaption);
            statGuides = new ChoiceBox();
            statGuides.Items.Add("Normal (albedo 0.1, normal 0.3)");
            statGuides.Items.Add("Strict (the papers': 0.02, 0.1)");
            statGuides.Items.Add("Loose (albedo 0.3, normal 1)");
            statGuides.SelectedIndex = 0;
            statGuides.HorizontalAlignment = HorizontalAlignment.Left;
            statGuides.ToolTip = "How different the albedo and normal of a neighbour may be. The papers' values suit guides without noise; the albedo and normal of a render with " +
                                 "few samples are noisy, and strict weights leave the pixels almost no neighbours";
            statBox.Children.Add(statGuides);
            statUseAlbedo = PanelKit.Check("Use the albedo layer", true);
            statUseAlbedo.ToolTip = "Neighbours with another albedo are different surfaces: they get no weight";
            statBox.Children.Add(statUseAlbedo);
            statUseNormal = PanelKit.Check("Use the normal layer", true);
            statUseNormal.ToolTip = "Neighbours with another normal are different surfaces: they get no weight";
            statBox.Children.Add(statUseNormal);
            // (for Open Image Denoise + StatER: the model of the filter for auxiliary images without noise, in its guide pass and in the progressive stage)
            statCleanAux = PanelKit.Check("Albedo and normal are noise free", false);
            statCleanAux.ToolTip = "The auxiliary images were rendered with many samples: Open Image Denoise uses its model for such, which keeps more detail, " +
                                   "for the image that guides StatER and for the progressive stage. It needs both the albedo and the normal layers; " +
                                   "with auxiliary images that still have noise, the noise comes through";
            statCleanAux.Visibility = Visibility.Collapsed;
            statBox.Children.Add(statCleanAux);
            statProgressive = PanelKit.Check("Progressive", false);
            statProgressive.ToolTip = "After Open Image Denoise + StatER: denoises the result again and mixes it with the result per pixel, from an estimate of the error of each " +
                                      "(Firmino, Frisvad, Jensen 2022), using the variance of the mean that the weights of StatER give. Needs the albedo and the normal";
            statProgressive.Visibility = Visibility.Collapsed;
            statBox.Children.Add(statProgressive);
            statSection = Section(statBox);
            statSection.Visibility = Visibility.Collapsed;
            panel.Children.Add(statSection);
            method.SelectionChanged += (object sender, SelectionChangedEventArgs e) =>
            {
                oidnSection.Visibility = MethodIndex == 0 ? Visibility.Visible : Visibility.Collapsed;
                statSection.Visibility = MethodIndex == 0 ? Visibility.Collapsed : Visibility.Visible;
                statProgressive.Visibility = MethodIndex == 3 ? Visibility.Visible : Visibility.Collapsed;
                statCleanAux.Visibility = MethodIndex == 3 ? Visibility.Visible : Visibility.Collapsed;
            };

            // What happens to the render
            StackPanel renderBox = new StackPanel();
            renderBox.Children.Add(Heading("Render"));
            pauseRender = PanelKit.Check("Pause the render while denoising", true);
            pauseRender.ToolTip = "The render is paused for the time of the filter, which uses every core, and goes on afterwards";
            renderBox.Children.Add(pauseRender);
            panel.Children.Add(Section(renderBox));

            // The button, the progress and the words of what is there
            StackPanel actionBox = new StackPanel();
            denoiseButton = new ThemedButton("", "Denoise", ThemedButtonStyle.Standard, 28);
            denoiseButton.HorizontalAlignment = HorizontalAlignment.Left;
            denoiseButton.Padding = new Thickness(14, 0, 14, 0);
            denoiseButton.ToolTip = "Denoise the image as it is now";
            denoiseButton.Click += (object sender, EventArgs e) =>
            {
                if (DenoiseRequested != null)
                {
                    DenoiseRequested(this, EventArgs.Empty);
                }
            };
            actionBox.Children.Add(denoiseButton);
            progress = new ProgressBar();
            progress.Height = 6;
            progress.Margin = new Thickness(0, 8, 0, 0);
            progress.Minimum = 0;
            progress.Maximum = 1;
            progress.Visibility = Visibility.Collapsed;
            actionBox.Children.Add(progress);
            status = PanelKit.Caption("");
            actionBox.Children.Add(status);
            Border last = Section(actionBox);
            last.BorderThickness = new Thickness(0);
            panel.Children.Add(last);
            // (nothing is known of a render yet: the progressive settings are off until the window says that it has the albedo and normal)
            UpdateProgressiveAvailability();
        }

        // Raised by the button: the window takes the image and denoises it
        public event EventHandler DenoiseRequested;

        // Raised by the menu: the denoised layer of the render is taken away
        public event EventHandler DiscardRequested;

        // Asked when the menu opens: whether there is an image to denoise, and whether there is a denoised layer to take away
        public Func<bool> CanDenoise;
        public Func<bool> CanDiscard;

        // 0: Open Image Denoise, 1: StatER (2025), 2: StatMC (2024), 3: Open Image Denoise, then StatER guided by it
        public int MethodIndex
        {
            get { return method.SelectedIndex < 0 ? 0 : method.SelectedIndex; }
        }

        public int StatRadius
        {
            get { return statRadius.SelectedIndex == 1 ? 10 : (statRadius.SelectedIndex == 2 ? 30 : 20); }
        }

        public float StatAlbedoSigma
        {
            get { return statGuides.SelectedIndex == 1 ? 0.02f : (statGuides.SelectedIndex == 2 ? 0.3f : 0.1f); }
        }

        public float StatNormalSigma
        {
            get { return statGuides.SelectedIndex == 1 ? 0.1f : (statGuides.SelectedIndex == 2 ? 1.0f : 0.3f); }
        }

        public bool StatUseAlbedo
        {
            get { return statUseAlbedo.IsChecked == true; }
        }

        public bool StatProgressive
        {
            get { return MethodIndex == 3 && statProgressive.IsChecked == true; }
        }

        public bool StatUseNormal
        {
            get { return statUseNormal.IsChecked == true; }
        }

        // Open Image Denoise + StatER: the albedo and the normal are free of noise (the filter's model for such)
        public bool StatCleanAux
        {
            get { return MethodIndex == 3 && statCleanAux.IsChecked == true; }
        }

        public int QualityIndex
        {
            get { return quality.SelectedIndex < 0 ? 0 : quality.SelectedIndex; }
        }

        public bool Hdr
        {
            get { return hdr.IsChecked == true; }
        }

        public bool UseAlbedo
        {
            get { return renderHasAlbedo && useAlbedo.IsChecked == true; }
        }

        public bool UseNormal
        {
            get { return renderHasAlbedo && renderHasNormal && useNormal.IsChecked == true; }
        }

        public bool CleanAux
        {
            get { return cleanAux.IsChecked == true; }
        }

        public bool Progressive
        {
            get { return progressive.IsChecked == true; }
        }

        // The number of runs of the filter that the estimate of the error uses
        public int ErrorEstimateRuns
        {
            get { return errorSamples.SelectedIndex == 1 ? 1 : 4; }
        }

        public bool PauseRender
        {
            get { return pauseRender.IsChecked == true; }
        }

        // Whether a denoise is under way (the button is off for it)
        public void SetBusy(bool busy)
        {
            denoiseButton.IsEnabled = !busy;
            progress.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
            progress.Value = 0;
        }

        public void SetProgress(double fraction)
        {
            progress.Value = Math.Max(0, Math.Min(1, fraction));
        }

        public void SetStatus(string text)
        {
            status.Text = text;
        }

        // The button is off where there is no image to denoise
        public void SetAvailable(bool available)
        {
            denoiseButton.IsEnabled = available;
        }

        // OidnPanel Private Methods
        private ContextMenu MakeMenu()
        {
            ContextMenu menu = ThemedMenu.Create();
            bool canDenoise = CanDenoise == null || CanDenoise();
            bool canDiscard = CanDiscard != null && CanDiscard();
            menu.Items.Add(ThemedMenu.Entry("_Denoise", Icons.Denoise, "", canDenoise, () =>
            {
                if (DenoiseRequested != null)
                {
                    DenoiseRequested(this, EventArgs.Empty);
                }
            }));
            menu.Items.Add(ThemedMenu.Entry("_Remove the denoised layer", Icons.ClearMask, "", canDiscard, () =>
            {
                if (DiscardRequested != null)
                {
                    DiscardRequested(this, EventArgs.Empty);
                }
            }));
            menu.Items.Add(ThemedMenu.Line());
            menu.Items.Add(ThemedMenu.Entry("Quality: _High", null, "", true, () => { quality.SelectedIndex = 0; }));
            menu.Items.Add(ThemedMenu.Entry("Quality: _Balanced", null, "", true, () => { quality.SelectedIndex = 1; }));
            menu.Items.Add(ThemedMenu.Entry("Quality: _Fast", null, "", true, () => { quality.SelectedIndex = 2; }));
            menu.Items.Add(ThemedMenu.Line());
            menu.Items.Add(ThemedMenu.Entry("Reset _settings", Icons.Reset, "", true, ResetSettings));
            return menu;
        }

        // Called by the window whenever the image changes: whether the render has the albedo and the normal outputs. The progressive filter
        // needs both (and the panel using them), so its settings are disabled, and the check is taken off, where they are missing
        public void SetAuxiliaryAvailable(bool hasAlbedo, bool hasNormal)
        {
            renderHasAlbedo = hasAlbedo;
            renderHasNormal = hasNormal;
            UpdateProgressiveAvailability();
        }

        private void UpdateProgressiveAvailability()
        {
            // (the albedo and the normal checks are for the outputs that the render has, and the filter takes the normal only with the albedo;
            // the choice of the person stays as it was while they are missing)
            bool albedoAvailable = renderHasAlbedo;
            bool normalAvailable = renderHasAlbedo && renderHasNormal;
            useAlbedo.IsEnabled = albedoAvailable;
            useAlbedo.Opacity = albedoAvailable ? 1 : 0.5;
            useAlbedo.ToolTip = albedoAvailable ? useAlbedoTip : "This render has no albedo output (add \"albedo\" to the \"aovs\" of the film).";
            useNormal.IsEnabled = normalAvailable;
            useNormal.Opacity = normalAvailable ? 1 : 0.5;
            useNormal.ToolTip = normalAvailable ? useNormalTip
                : (!renderHasNormal ? "This render has no normal output (add \"normal\" to the \"aovs\" of the film)." : "The normal layer is used with the albedo layer, which this render does not have.");
            bool available = UseAlbedo && UseNormal;
            if (!available)
            {
                progressive.IsChecked = false;
            }
            progressive.IsEnabled = available;
            errorCaption.IsEnabled = available;
            errorSamples.IsEnabled = available;
            progressive.Opacity = available ? 1 : 0.5;
            errorCaption.Opacity = available ? 1 : 0.5;
            errorSamples.Opacity = available ? 1 : 0.5;
            if (available)
            {
                progressive.ToolTip = progressiveTip;
            }
            else
            {
                string missing = !renderHasAlbedo || !renderHasNormal
                    ? "This render has no " + (!renderHasAlbedo && !renderHasNormal ? "albedo and normal outputs" : (!renderHasAlbedo ? "albedo output" : "normal output")) +
                      " (add them to the \"aovs\" of the film)."
                    : "Turn on the use of the albedo and normal layers above.";
                progressive.ToolTip = "Progressive denoising needs the albedo and the normal layers. " + missing;
            }
        }

        // Every setting back to its default
        private void ResetSettings()
        {
            quality.SelectedIndex = 0;
            hdr.IsChecked = true;
            useAlbedo.IsChecked = true;
            useNormal.IsChecked = true;
            cleanAux.IsChecked = false;
            progressive.IsChecked = false;
            errorSamples.SelectedIndex = 0;
            pauseRender.IsChecked = true;
            method.SelectedIndex = 0;
            statRadius.SelectedIndex = 0;
            statGuides.SelectedIndex = 0;
            statUseAlbedo.IsChecked = true;
            statCleanAux.IsChecked = false;
            statUseNormal.IsChecked = true;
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

        // OidnPanel Private Members
        private readonly ChoiceBox quality, errorSamples;
        private readonly ChoiceBox method, statRadius, statGuides;
        private readonly CheckBox statUseAlbedo, statUseNormal;
        private CheckBox statProgressive;
        private CheckBox statCleanAux;
        private readonly Border oidnSection, statSection;
        private readonly TextBlock statCaption;
        private readonly CheckBox hdr, useAlbedo, useNormal, cleanAux, progressive, pauseRender;
        private TextBlock errorCaption;
        private bool renderHasAlbedo, renderHasNormal;
        private string progressiveTip, useAlbedoTip, useNormalTip;
        private readonly ThemedButton denoiseButton;
        private readonly ProgressBar progress;
        private readonly TextBlock status;
    }

    // DenoisedImage Definition: the colour that Open Image Denoise made of an image of the render, as the Layers panel lists it
    public sealed class DenoisedImage
    {
        public DenoisedImage(float[] rgb, int width, int height)
        {
            Rgb = rgb;
            Width = width;
            Height = height;
        }

        public float[] Rgb { get; private set; }
        public int Width { get; private set; }
        public int Height { get; private set; }

        // The group of the denoised image: shown as radiance, as the colour of the render is
        public ChannelGroup Group()
        {
            ChannelGroup group = new ChannelGroup("oidn", "Denoised", new string[] { "oidn.R", "oidn.G", "oidn.B" }, new string[] { "R", "G", "B" }, ChannelDisplay.Colour, false, false);
            group.ExternalData = Rgb;
            group.ExternalWidth = Width;
            group.ExternalHeight = Height;
            return group;
        }
    }
}
