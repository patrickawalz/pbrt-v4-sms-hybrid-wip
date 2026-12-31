// (not in pbrt-v4) magiview3/MainWindow.xaml.cs
//
// A window on progressive renders. Each scene that is loaded is rendered by a process of its own (RenderWorker, renderworker.cs) and has a
// tab in the title bar (RenderTab, RenderTabHeader): the process writes its images into memory that it shares with the window
// (SharedRender, sharedrender.cs), and the window shows the image of the tab that is chosen. The buttons ask the process of that tab to
// pause, resume, stop and change its threads. The window around the film is a DockSite (src/controls/DockSite.cs): the Layers (with their
// channels), Light groups and Navigator panels dock at its sides, float, and tab together as those of Photoshop do, and the layout is kept
// between runs. A change to a light group is written to the process of the tab, which makes the image again, of a render that is running,
// paused or finished alike. A process that fails ends only its tab.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using controls;
using pbrt;

namespace magiview3
{
    public partial class MainWindow : Window
    {
        public MainWindow()
        {
            // The numbers of scene files and images are read and written the same on every machine
            CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
            Thread.CurrentThread.CurrentCulture = CultureInfo.InvariantCulture;
            App.Log("window: InitializeComponent");
            InitializeComponent();
            openButton.Content = Icons.Draw(Icons.OpenScene, DockTheme.Text, 18);
            StateChanged += OnStateChanged;
            // (a scene named on the command line is opened and rendered once the window is up)
            Loaded += OnLoaded;
            App.Log("window: components made");
            App.Log("window: toolbar");
            imageToolbar = new ImageToolbar(zoomPanel);
            filmHost.Children.Add(imageToolbar);
            imageToolbar.Bar.Host(filmHost);
            imageToolbar.Attach(filmHost);
            // (the importance mask: strokes and selections on the film, and the contextual bar under the tools)
            zoomPanel.Stroke += OnMaskStroke;
            zoomPanel.Selected += OnMaskSelected;
            zoomPanel.WandClicked += OnMaskWand;
            zoomPanel.BucketClicked += OnMaskBucket;
            zoomPanel.BrushRadius = imageToolbar.Options.Radius;
            zoomPanel.BrushHardness = imageToolbar.Options.Hardness;
            zoomPanel.BrushSquare = imageToolbar.Options.SquareTip;
            imageToolbar.Options.BrushChanged += (object sender, EventArgs e) =>
            {
                zoomPanel.BrushRadius = imageToolbar.Options.Radius;
                zoomPanel.BrushHardness = imageToolbar.Options.Hardness;
                zoomPanel.BrushSquare = imageToolbar.Options.SquareTip;
                ShowBrushPreview();
            };
            ShowBrushPreview();
            // (the window of the noise aware importance: a panel of the dock, made with the others)
            noisePanel = new NoiseAwarePanel();
            noisePanel.FireflyChanged += (object sender, EventArgs e) =>
            {
                SendNoiseSettings();
            };
            imageToolbar.FillClicked += (object sender, EventArgs e) => FillMask(imageToolbar.Options.Intensity, false);
            imageToolbar.ClearClicked += (object sender, EventArgs e) => FillMask(0, true);
            imageToolbar.DeselectClicked += (object sender, EventArgs e) => ChangeSelection(false);
            imageToolbar.InvertClicked += (object sender, EventArgs e) => ChangeSelection(true);
            noisePanel.OverlayChanged += (object sender, EventArgs e) => ShowMaskOverlay();
            noisePanel.LayersChanged += (object sender, EventArgs e) =>
            {
                if (current != null && current.LatestImage != null)
                {
                    ShowImage(current.LatestImage);
                }
            };
            noisePanel.BlendChanged += (object sender, EventArgs e) =>
            {
                if (current != null)
                {
                    current.SetMaskBlend(noisePanel.Blend);
                }
            };
            zoomBar = new ZoomBar(zoomPanel);
            filmHost.Children.Add(zoomBar);
            zoomBar.Attach(filmHost);
            // (the bars of the film are there once there is a render to see: not while no scene has been opened)
            ShowFilmBars();
            MakeTabList();
            tabShadow.Strips.Add(pinnedStrip);
            tabShadow.Strips.Add(tabStrip);
            tabShadow.Body = toolbarBar;
            rulerTop.Panel = zoomPanel;
            rulerLeft.Panel = zoomPanel;
            // (the squares of the transparency grid keep their size on the screen: they are in the grid of the film, which the zoom scales)
            // (and the size of a square is that of the Windows scale of the screen, as the controls of the film are: 8 units of the window, 12 pixels at 150%)
            zoomPanel.ZoomFactorChanged += (object sender, EventArgs e) =>
            {
                SetCheckerboardScale();
            };
            this.DpiChanged += (object sender, DpiChangedEventArgs e) =>
            {
                SetCheckerboardScale();
            };
            SetCheckerboardScale();
            zoomPanel.PreviewMouseMove += OnFilmMouseMove;
            zoomPanel.MouseLeave += (object sender, System.Windows.Input.MouseEventArgs e) =>
            {
                rulerTop.Mark = double.NaN;
                rulerLeft.Mark = double.NaN;
            };
            FadeUnitWithText(haltSppBox);
            FadeUnitWithText(haltTimeBox);
            FadeUnitWithText(intervalBox);
            haltSppBox.TextChanged += OnRenderOptionChanged;
            haltTimeBox.TextChanged += OnRenderOptionChanged;
            intervalBox.TextChanged += OnRenderOptionChanged;
            haltSppBox.LostFocus += (object sender, RoutedEventArgs e) => CommitHaltLimits();
            haltTimeBox.LostFocus += (object sender, RoutedEventArgs e) => CommitHaltLimits();
            haltSppBox.KeyDown += OnHaltBoxKey;
            haltTimeBox.KeyDown += OnHaltBoxKey;
            // (started before the panels: the colours of a black body in the Light groups panel need the tables of the colour matching functions)
            // The renderer is started once for the life of the window
            PBRTOptions options = new PBRTOptions();
            // (the progress bars, warnings, errors and the verbose log of the renderer go to the console of the window)
            options.quiet = false;
            options.logLevel = LogLevel.Verbose;
            pbrt.pbrt.InitPBRT(options);
            App.Log("window: renderer started");
            RenderTab.CleanOldRuns();
            App.Log("window: panels");
            zoomPanel.ContextMenuOpening += OnFilmMenuOpening;
            MakePanels();
            App.Log("window: panels made");
            threadsText.Text = pbrt.pbrt.RunningThreads().ToString(CultureInfo.InvariantCulture);
            statusTimer = new DispatcherTimer();
            statusTimer.Interval = TimeSpan.FromMilliseconds(100);
            statusTimer.Tick += OnStatusTick;
            statusTimer.Start();
        }

        // MainWindow Protected Methods
        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            ApplyBackdrop();
            systemMenu.Attach(this);
            HwndSource source = HwndSource.FromHwnd(new WindowInteropHelper(this).Handle);
            if (source != null)
            {
                source.AddHook(OnWindowMessage);
            }
        }

        // MainWindow Private Methods
        // The backdrop is made again when the theme, the colours or the composition of the desktop change
        private IntPtr OnWindowMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            const int WM_SETTINGCHANGE = 0x001A;
            const int WM_THEMECHANGED = 0x031A;
            const int WM_DWMCOMPOSITIONCHANGED = 0x031E;
            const int WM_DWMCOLORIZATIONCOLORCHANGED = 0x0320;
            if (message == WM_SETTINGCHANGE || message == WM_THEMECHANGED || message == WM_DWMCOMPOSITIONCHANGED || message == WM_DWMCOLORIZATIONCOLORCHANGED)
            {
                Dispatcher.BeginInvoke(new Action(ApplyBackdrop));
            }
            return IntPtr.Zero;
        }

        // The backdrop of the system (acrylic) shows through the translucent parts of the window; where there is none, the window is solid
        private void ApplyBackdrop()
        {
            bool applied = WindowBackdropHelper.SetBackdrop(this, BackdropType.TransientWindow, DockTheme.Dark, null, 0.0);
            WindowBackdropHelper.SetCornerPreference(this, WindowCornerPreference.Round);
            WindowBackdropHelper.SetTitleBarColors(this, Colors.Transparent, DockTheme.Dark ? Colors.White : (Color?)null);
            App.Log("window: backdrop " + (applied ? "applied" : "not applied"));
        }

        // A maximised window overhangs the screen by the width of its frame
        private void OnStateChanged(object sender, EventArgs e)
        {
            rootGrid.Margin = WindowState == WindowState.Maximized ? new Thickness(SystemParameters.WindowResizeBorderThickness.Left + 1) : new Thickness(0);
        }

        // A press of the icon opens the system menu below it, and a double press closes the window, as with the icon of any window
        private void OnIconPressed(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;
            if (e.ClickCount == 2)
            {
                Close();
                return;
            }
            ShowSystemMenuBelowIcon();
        }

        // The right button on the icon opens the system menu too
        private void OnIconRightClicked(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;
            ShowSystemMenuBelowIcon();
        }

        private void ShowSystemMenuBelowIcon()
        {
            // (the system menu is the one of this window, put up by SystemMenu without the animation of the system, in the pixels of the screen)
            systemMenu.Show(this, appIcon.PointToScreen(new Point(0, appIcon.ActualHeight)));
        }

        private void OnOpen(object sender, RoutedEventArgs e)
        {
            OpenFileDialog dialog = new OpenFileDialog();
            dialog.Filter = "pbrt scenes (*.pbrt)|*.pbrt|All files (*.*)|*.*";
            if (dialog.ShowDialog(this) == true)
            {
                OpenScene(dialog.FileName);
            }
        }

        // A scene is rendered, in a process and a tab of its own, as soon as it is loaded: whether it was chosen in the dialog, dropped on
        // the window or named on the command line
        private void OpenScene(string file)
        {
            ConsoleWindow.Message("opened " + file);
            RenderTab tab = new RenderTab(file);
            RenderTabHeader header = new RenderTabHeader(tab);
            header.Selected += OnTabSelected;
            header.CloseRequested += OnTabClosed;
            header.UnpinRequested += (object sender, EventArgs e) => SetPinned(header, false);
            header.Moved += OnTabMoved;
            header.ContextMenuOpening += OnTabMenuOpening;
            tabs.Add(header);
            tabStrip.Children.Add(header);
            SelectTab(header);
            StartRender(tab);
        }

        // The render of a tab begins in a new process, with what the toolbar says now
        private void StartRender(RenderTab tab)
        {
            try
            {
                // (the halt conditions are kept by the window, which stops the render when one is reached: the process is told to go on until then)
                tab.Start(int.MaxValue, 0, Math.Max(0.05, Number(intervalBox)));
            }
            catch (Exception exception)
            {
                ConsoleWindow.WriteLine(DateTime.Now.ToString("HH:mm:ss") + " the render of " + tab.SceneFile + " could not be started: " + exception);
                ConsoleWindow.Show();
            }
            ShowState();
        }

        private void OnTabSelected(object sender, EventArgs e)
        {
            SelectTab((RenderTabHeader)sender);
        }

        // The tabs were dragged into another order: the list follows the strip
        private void OnTabMoved(object sender, EventArgs e)
        {
            SortTabs();
        }

        // The list follows the strips: the pinned tabs, then the others
        private void SortTabs()
        {
            tabs.Sort((RenderTabHeader a, RenderTabHeader b) => TabPlace(a).CompareTo(TabPlace(b)));
        }

        private int TabPlace(RenderTabHeader header)
        {
            return header.IsPinned ? pinnedStrip.Children.IndexOf(header) : 1000 + tabStrip.Children.IndexOf(header);
        }

        // The tab is closed: its process is ended and its files are deleted
        private void OnTabClosed(object sender, EventArgs e)
        {
            RenderTabHeader header = (RenderTabHeader)sender;
            int index = tabs.IndexOf(header);
            bool wasCurrent = header.Tab == current;
            // (the wait for the render process to end is not on this thread: the tab is gone from the window at once)
            header.Tab.CloseInBackground();
            tabs.Remove(header);
            pinnedStrip.Children.Remove(header);
            tabStrip.Children.Remove(header);
            if (wasCurrent)
            {
                SelectTab(tabs.Count == 0 ? null : tabs[Math.Min(index, tabs.Count - 1)]);
            }
        }

        // The tab is the one that the window shows: its image, its light groups, its state
        private void SelectTab(RenderTabHeader chosen)
        {
            // (what was typed in the boxes of the tab that was shown counts)
            CommitHaltLimits();
            foreach (RenderTabHeader header in tabs)
            {
                header.IsSelected = header == chosen;
            }
            current = chosen == null ? null : chosen.Tab;
            if (chosen != null)
            {
                // (the tab is brought into view where the strip scrolls)
                (chosen.IsPinned ? pinnedStrip : tabStrip).ScrollIntoView(chosen);
            }
            ShowFilmBars();
            ShowNoiseAwareTools();
            RefreshActivityAvailability();
            ShowRenderOptions();
            ShowMaskOverlay();
            // (the exposure, temperature and colours of the combined image are those of the render that is shown)
            lightPanel.ViewSettings = current != null ? current.ViewSettings : null;
            exposurePanel.ViewSettings = lightPanel.ViewSettings;
            filmImage.Source = null;
            navigator.Picture = null;
            bitmap = null;
            if (current != null && current.LatestImage != null)
            {
                ShowImage(current.LatestImage);
            }
            else
            {
                // (nothing rendered to show the groups of)
                lightPanel.Clear();
                exposurePanel.SetStatistics(double.NaN, double.NaN);
                layersPanel.Clear();
                histogram.Clear();
            }
            ShowStatus();
            ShowState();
        }

        // The tools and the zoom bar over the film are not shown (and cannot come to the cursor) while there is no render tab
        // The unit shown under the text of a text box (its Tag) fades out once the text is changed from the value it began with, and fades back
        // in when the text is empty again or is that first value
        private static void FadeUnitWithText(TextBox box)
        {
            string first = box.Text;
            box.TextChanged += (object sender, TextChangedEventArgs e) =>
            {
                box.ApplyTemplate();
                TextBlock unit = box.Template.FindName("unit", box) as TextBlock;
                if (unit == null)
                {
                    return;
                }
                bool plain = box.Text.Length == 0 || box.Text == first;
                System.Windows.Media.Animation.DoubleAnimation fade = new System.Windows.Media.Animation.DoubleAnimation(plain ? 1 : 0, TimeSpan.FromMilliseconds(180));
                unit.BeginAnimation(UIElement.OpacityProperty, fade);
            };
        }

        // The text of the halt and update boxes is kept in the tab that is shown: each scene has its own
        private bool showingOptions;

        private void OnRenderOptionChanged(object sender, TextChangedEventArgs e)
        {
            if (showingOptions || current == null)
            {
                return;
            }
            current.HaltSppText = haltSppBox.Text;
            current.HaltTimeText = haltTimeBox.Text;
            current.UpdateText = intervalBox.Text;
        }

        // The halt conditions count once they are entered: with Enter or by leaving the box (not with each key, as "1" on the way to "100"
        // would stop the render)
        private void CommitHaltLimits()
        {
            if (current != null)
            {
                current.HaltSppLimit = TypedNumber(haltSppBox.Text);
                current.HaltTimeLimit = TypedNumber(haltTimeBox.Text);
            }
        }

        private void OnHaltBoxKey(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (e.Key == System.Windows.Input.Key.Enter || e.Key == System.Windows.Input.Key.Return)
            {
                CommitHaltLimits();
                e.Handled = true;
            }
        }

        private static double TypedNumber(string text)
        {
            double value;
            return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && value >= 0 ? value : 0;
        }

        // The boxes show what the tab has; the group of them (and the threads) is not there while no scene is open
        private void ShowRenderOptions()
        {
            renderOptions.Visibility = current != null ? Visibility.Visible : Visibility.Collapsed;
            if (current == null)
            {
                return;
            }
            showingOptions = true;
            haltSppBox.Text = current.HaltSppText;
            haltTimeBox.Text = current.HaltTimeText;
            intervalBox.Text = current.UpdateText;
            showingOptions = false;
        }

        private void ShowFilmBars()
        {
            Visibility visibility = tabs.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            imageToolbar.Visibility = visibility;
            imageToolbar.Bar.Hosted = visibility == Visibility.Visible;
            zoomBar.Visibility = visibility;
        }

        private void OnConsole(object sender, RoutedEventArgs e)
        {
            ConsoleWindow.Toggle();
            ConsoleWindow.Message("console " + (ConsoleWindow.IsVisible ? "shown" : "hidden"));
            consoleButton.Background = ConsoleWindow.IsVisible ? DockTheme.ButtonHover : Brushes.Transparent;
            consoleButton.ToolTip = ConsoleWindow.IsVisible ? "Hide Console" : "Show Console";
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            string[] arguments = Environment.GetCommandLineArgs();
            if (arguments.Length > 1 && File.Exists(arguments[1]))
            {
                OpenScene(Path.GetFullPath(arguments[1]));
            }
        }

        private void OnDropFile(object sender, DragEventArgs e)
        {
            string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (files == null)
            {
                return;
            }
            // (only scenes are rendered: a picture or any other file dropped on the window is told so, and is not parsed as a scene)
            foreach (string file in files)
            {
                if (string.Equals(Path.GetExtension(file), ".pbrt", StringComparison.OrdinalIgnoreCase))
                {
                    OpenScene(file);
                }
                else
                {
                    ConsoleWindow.WriteLine(DateTime.Now.ToString("HH:mm:ss") + " " + Path.GetFileName(file) + " is not a scene (.pbrt): not opened");
                    ConsoleWindow.Show();
                }
            }
        }

        private static double Number(TextBox box)
        {
            double value;
            if (!double.TryParse(box.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) || value < 0)
            {
                value = 0;
                box.Text = "0";
            }
            return value;
        }

        // The one button: it pauses the render of the tab while it runs, resumes it while it is paused, and renders the scene again
        // (in a new process) when it has ended
        private void OnStartPause(object sender, RoutedEventArgs e)
        {
            RenderTab tab = current;
            if (tab == null)
            {
                return;
            }
            if (!tab.IsActive)
            {
                StartRender(tab);
                return;
            }
            if (tab.IsPaused)
            {
                tab.Resume();
            }
            else
            {
                tab.Pause();
            }
            ShowState();
        }

        // The button shows a play when nothing runs or the render is paused and a pause while it runs; the stop button is there while a
        // render is (running or paused)
        private void ShowState()
        {
            RenderTab tab = current;
            bool active = tab != null && tab.IsActive;
            bool running = active && !tab.IsPaused;
            startIcon.Data = Geometry.Parse(running ? Icons.Pause : Icons.Play);
            startButton.ToolTip = !active ? "Start" : (running ? "Pause" : "Resume");
            startButton.IsEnabled = tab != null && !tab.IsStopping;
            stopButton.IsEnabled = active && !tab.IsStopping;
            fewerButton.IsEnabled = active;
            moreButton.IsEnabled = active;
            saveButton.IsEnabled = tab != null && tab.LatestImage != null;
            threadsText.Text = (tab == null ? 0 : tab.Threads).ToString(CultureInfo.InvariantCulture);
        }

        private void OnStop(object sender, RoutedEventArgs e)
        {
            if (current != null && current.IsActive)
            {
                // (the pass under way is finished first)
                current.Stop();
                ShowState();
            }
        }

        private void OnFewerThreads(object sender, RoutedEventArgs e)
        {
            if (current != null && current.IsActive)
            {
                current.SetThreads(current.Threads - 1);
            }
        }

        private void OnMoreThreads(object sender, RoutedEventArgs e)
        {
            if (current != null && current.IsActive)
            {
                current.SetThreads(current.Threads + 1);
            }
        }

        // The exposure, temperature and colours are those of the Global section of the Light Groups panel and of the Exposure panel: a change of one is made in the
        // other (which does not raise a change of its own)
        private void OnLightGroupsExposure(object sender, EventArgs e)
        {
            exposurePanel.ViewSettings = lightPanel.ViewSettings;
            OnExposure(sender, e);
        }

        private void OnExposurePanel(object sender, EventArgs e)
        {
            lightPanel.ViewSettings = exposurePanel.ViewSettings;
            OnExposure(sender, e);
        }

        // Auto: the exposure that puts the geometric mean of the luminance of the image at middle grey
        private void OnAutoExposure(object sender, EventArgs e)
        {
            ChannelGroup chosen = layersPanel.SelectedGroup;
            if (current == null || current.LatestImage == null || chosen == null)
            {
                return;
            }
            int width, height;
            float[] values = ChannelModel.Gather(current.LatestImage, chosen, 4, out width, out height);
            double mean, clipped, logMean;
            if (ChannelModel.Measure(values, width * height, chosen, 1, lightPanel.Gain, out mean, out clipped, out logMean) && logMean > 0)
            {
                // (the white point divides the values: a white point of 1 is what the exposure is for)
                exposurePanel.Exposure = Math.Round(Math.Log(0.18 * exposurePanel.WhitePoint / logMean, 2), 1);
            }
        }

        private void OnExposure(object sender, EventArgs e)
        {
            if (current != null)
            {
                current.ViewSettings = lightPanel.ViewSettings;
            }
            if (current != null && current.LatestImage != null)
            {
                ShowImage(current.LatestImage);
            }
        }

        // The image that is shown goes to the clipboard
        private void CopyImage()
        {
            if (bitmap == null)
            {
                return;
            }
            try
            {
                Clipboard.SetImage(bitmap);
            }
            catch (Exception)
            {
                // (the clipboard is in use by another program)
            }
        }

        private void OnSave(object sender, RoutedEventArgs e)
        {
            if (current == null || current.LatestImage == null)
            {
                return;
            }
            SaveFileDialog dialog = new SaveFileDialog();
            dialog.Filter = "OpenEXR (*.exr)|*.exr|PNG (*.png)|*.png";
            if (dialog.ShowDialog(this) == true)
            {
                // The image as the layers are set now, with the layers
                current.LatestImage.Write(dialog.FileName, new pbrt.ImageMetadata());
            }
        }

        // Every tenth of a second: what each render process has written, and the status of the tab that is shown
        private void OnStatusTick(object sender, EventArgs e)
        {
            bool memoryLines = DateTime.UtcNow - lastMemoryLine > TimeSpan.FromSeconds(10);
            if (memoryLines)
            {
                lastMemoryLine = DateTime.UtcNow;
            }
            foreach (RenderTabHeader header in tabs)
            {
                RenderTab tab = header.Tab;
                bool changed = tab.Poll();
                header.ShowState();
                // (the halt conditions of the tab, as they are now: the render is stopped when its samples per pixel or its seconds reach one)
                if (tab.IsActive && !tab.IsStopping)
                {
                    double haltSpp = tab.HaltSppLimit;
                    double haltTime = tab.HaltTimeLimit;
                    if ((haltSpp > 0 && tab.ImageSpp >= haltSpp) || (haltTime > 0 && tab.Elapsed >= haltTime))
                    {
                        tab.Stop();
                    }
                }
                if (changed && tab == current)
                {
                    ShowImage(tab.LatestImage);
                    if (pipelinePanel.AutoUpdate && !pipelineRunning)
                    {
                        OnPipelineRequested(this, EventArgs.Empty);
                    }
                }
                // (while a render runs, its memory is written to the console every ten seconds)
                if (memoryLines && tab.IsActive)
                {
                    ConsoleWindow.Message(string.Format(CultureInfo.InvariantCulture, "[{0}] memory: {1:F0} MB in use by the render process, {2} passes, {3:F0} s",
                                                        tab.Title, tab.ProcessMemory, tab.Passes, tab.Elapsed));
                }
            }
            ShowNoiseAwareTools();
            RefreshActivityAvailability();
            ShowStatus();
            ShowState();
        }

        // The selection and mask tools with their options bar, the Brush and Noise Aware windows and their menu items are there for a render that uses
        // the noise aware importance only (a window of them that is open is closed when the render shown has none, and opened again when one has)
        // The settings of the Noise Aware window go to the render shown (the render takes them at the end of its next stage)
        private void SendNoiseSettings()
        {
            if (current != null)
            {
                if (noisePanel.LuminanceScale >= 0)
                {
                    current.SetLuminanceScale(noisePanel.LuminanceScale);
                }
                current.SetPathOutliers(noisePanel.PathOutliers);
                current.SetNoiseSettings(noisePanel.FireflyBoost, noisePanel.FireflyGrow, noisePanel.PilotShare, noisePanel.NoiseShare, noisePanel.TailShare);
            }
        }

        // (the render only takes what the viewer sets, so a render that starts with the window at fireflies 100 would otherwise use the settings of its
        // scene until the user touched a slider: the settings go to every render when it has said that it is noise aware)

        private void ShowNoiseAwareTools()
        {
            if (current != null && current.NoiseAware && !current.NoiseSettingsSent)
            {
                current.NoiseSettingsSent = true;
                SendNoiseSettings();
            }
            // (the box of what the samples follow shows what the render shown follows: the user's choice for it, or what its scene says)
            if (current != targetShownFor)
            {
                targetShownFor = current;
                noisePanel.ForgetLuminanceScale();
            }
            if (current != null)
            {
                noisePanel.ShowLuminanceScale(current.LuminanceScale);
            }
            bool on = current != null && current.NoiseAware;
            if (on == noiseToolsShown)
            {
                return;
            }
            noiseToolsShown = on;
            imageToolbar.NoiseAware = on;
            brushMenu.IsVisible = on;
            noiseMenu.IsVisible = on;
            // (the windows stay where they are: a window that was opened and moved is not closed and opened again for the next scene, which put it back in
            // its default place every time; for a render without the noise aware importance they are only dimmed)
            noisePanel.IsEnabled = on;
            imageToolbar.Options.IsEnabled = on;
            if (!on)
            {
                if (!noiseToolsEverShown)
                {
                    // (the windows that the layout starts with are closed before a render with the noise aware importance has been shown)
                    if (dockSite.IsOpen(brushItem))
                    {
                        dockSite.Close(brushItem);
                    }
                    if (dockSite.IsOpen(noiseItem))
                    {
                        dockSite.Close(noiseItem);
                    }
                }
                maskImage.Opacity = 0;
            }
            else
            {
                if (!noiseToolsEverShown)
                {
                    // (the first render with the noise aware importance: the Noise Aware window is open by default, beside the Layers, and so is Exposure)
                    noiseToolsEverShown = true;
                    if (!dockSite.IsOpen(noiseItem))
                    {
                        dockSite.OpenWith(noiseItem, layersItem);
                        noisePlaced = true;
                    }
                    if (!dockSite.IsOpen(exposureItem))
                    {
                        dockSite.OpenWith(exposureItem, exposurePlaced ? null : dockSite.IsOpen(lightItem) ? lightItem : layersItem);
                    }
                    exposurePlaced = true;
                }
                ShowMaskOverlay();
            }
        }

        private bool noiseToolsShown = true, noiseToolsEverShown;

        // The first letter of each word a capital ("generating bootstrap paths" is "Generating Bootstrap Paths")
        private static string TitleCase(string text)
        {
            char[] letters = text.ToCharArray();
            bool start = true;
            for (int i = 0; i < letters.Length; ++i)
            {
                if (letters[i] == ' ')
                {
                    start = true;
                }
                else
                {
                    if (start)
                    {
                        letters[i] = char.ToUpperInvariant(letters[i]);
                    }
                    start = false;
                }
            }
            return new string(letters);
        }

        // The cell of the state is a bar filled to the share of the stage that is done (a stage that has none shows no bar)
        private void ShowStageProgress(double fraction, bool shown)
        {
            statusFill.Visibility = shown ? Visibility.Visible : Visibility.Collapsed;
            statusFillScale.ScaleX = shown ? Math.Max(0, Math.Min(1, fraction)) : 0;
            statusCell.MinWidth = shown ? 330 : 0;
        }

        private void ShowStatus()
        {
            ShowStageProgress(0, false);
            RenderTab tab = current;
            if (tab == null)
            {
                statusText.Text = "No Render";
                fileText.Text = "";
                fileSeparator.Visibility = Visibility.Collapsed;
                return;
            }
            fileText.Text = tab.SceneFile;
            fileSeparator.Visibility = string.IsNullOrEmpty(tab.SceneFile) ? Visibility.Collapsed : Visibility.Visible;
            if (tab.State == RenderState.Failed)
            {
                statusText.Text = "Failed: " + tab.Failure;
                return;
            }
            // (before the first pass, the work that is being done and the share of it that is done: the bootstrap of mlt)
            string phase = tab.IsActive ? tab.Phase : "";
            if (phase.Length > 0)
            {
                ShowStageProgress(tab.PhaseFraction, true);
                statusText.Text = string.Format(CultureInfo.InvariantCulture, "{0}   {1:F0}%   {2}", TitleCase(phase), 100 * tab.PhaseFraction,
                                                tab.State == RenderState.Paused ? "Paused" : "Starting");
                return;
            }
            string state = tab.State == RenderState.Starting ? "Starting" : (tab.State == RenderState.Rendering ? "Rendering" : (tab.State == RenderState.Paused ? "Paused" : "Finished"));
            // The samples taken so far: those of each pixel of the image, a megasample being a million
            double pixels = bitmap != null ? (double)bitmap.PixelWidth * bitmap.PixelHeight : 0;
            double megaSamples = tab.Elapsed > 0 ? tab.ImageSpp * pixels / 1e6 / tab.Elapsed : 0;
            statusText.Text = string.Format(CultureInfo.InvariantCulture, "{0}   {1} Passes   {2:F1} s   {3:F2} Passes/s   {4:F2} MSamples/s   Image At {5:F2} Spp",
                                            state, tab.Passes, tab.Elapsed, tab.Elapsed > 0 ? tab.Passes / tab.Elapsed : 0, megaSamples, tab.ImageSpp);
        }

        // The panels, docked as the layout kept from the last run says, or by default
        private void MakePanels()
        {
            layersPanel = new LayersPanel();
            layersPanel.SelectionChanged += OnChannelChosen;
            lightPanel = new LightGroupsPanel();
            lightPanel.Changed += OnLightGroupsChanged;
            lightPanel.ViewChanged += OnLightGroupsExposure;
            exposurePanel = new ExposurePanel();
            exposurePanel.ViewChanged += OnExposurePanel;
            exposurePanel.AutoRequested += OnAutoExposure;
            exposurePanel.ApplyToAllTabsRequested += (object sender, EventArgs e) => { ApplyExposureToAllTabs(); };
            exposurePanel.CanApplyToAllTabs = () => tabs.Count > 1;
            navigator = new Navigator();
            navigator.Attach(zoomPanel);
            layersItem = new DockPanelItem("layers", "Layers", layersPanel);
            layersItem.Icon = Icons.Layers;
            lightItem = new DockPanelItem("lightgroups", "Light Groups", lightPanel);
            lightItem.Icon = Icons.Light;
            exposureItem = new DockPanelItem("exposure", "Exposure", exposurePanel);
            exposureItem.Icon = Icons.Exposure;
            navigatorItem = new DockPanelItem("navigator", "Navigator", navigator);
            navigatorItem.Icon = Icons.Navigator;
            histogram = new HistogramPanel();
            histogramItem = new DockPanelItem("histogram", "Histogram", histogram);
            histogramItem.Icon = Icons.Histogram;
            brushItem = new DockPanelItem("brush", "Brush", imageToolbar.Options);
            brushItem.Icon = Icons.BrushTool;
            noiseItem = new DockPanelItem("noiseaware", "Noise Aware", noisePanel);
            noiseItem.Icon = Icons.NoiseAware;
            oidnPanel = new OidnPanel();
            oidnPanel.DenoiseRequested += OnDenoiseRequested;
            oidnPanel.CanDenoise = () => current != null && current.LatestImage != null && !denoising;
            oidnPanel.CanDiscard = () => current != null && current.Denoised != null;
            oidnPanel.DiscardRequested += (object sender, EventArgs e) =>
            {
                if (current != null)
                {
                    current.Denoised = null;
                    oidnPanel.SetStatus("");
                    if (current.LatestImage != null)
                    {
                        ShowImage(current.LatestImage);
                    }
                }
            };
            oidnItem = new DockPanelItem("denoise", "Denoise", oidnPanel);
            oidnItem.Icon = Icons.Denoise;
            pipelinePanel = new PipelinePanel();
            pipelinePanel.RunRequested += OnPipelineRequested;
            pipelinePanel.CanRun = () => current != null && current.LatestImage != null;
            pipelinePanel.CanDiscard = () => current != null && current.PipelineLayers != null;
            pipelinePanel.DiscardRequested += (object sender, EventArgs e) =>
            {
                if (current != null)
                {
                    current.PipelineLayers = null;
                    pipelinePanel.SetStatus("");
                    if (current.LatestImage != null)
                    {
                        ShowImage(current.LatestImage);
                    }
                }
            };
            pipelineItem = new DockPanelItem("pipeline", "Pipeline", pipelinePanel);
            pipelineItem.Icon = PipelinePanel.Icon;
            // (known to the site but closed: the Window menu opens it, beside the Navigator the first time)
            dockSite.Items.Add(exposureItem);
            dockSite.Items.Add(histogramItem);
            dockSite.Items.Add(brushItem);
            dockSite.Items.Add(noiseItem);
            dockSite.Items.Add(oidnItem);
            dockSite.Items.Add(pipelineItem);
            dockSite.Center = filmHost;
            App.Log("panels: default layout");
            DefaultLayout();
            App.Log("panels: activity bar");
            BuildActivityBar();
            App.Log("panels: layout file");
            if (File.Exists(LayoutFile))
            {
                try
                {
                    dockSite.RestoreLayout(File.ReadAllText(LayoutFile));
                }
                catch (Exception)
                {
                    DefaultLayout();
                }
            }
        }

        private void DefaultLayout()
        {
            // (the panels are docked, or put back, in their places: Light groups at the left, Navigator over Layers at the right)
            histogramPlaced = false;
            exposurePlaced = false;
            brushPlaced = false;
            noisePlaced = false;
            oidnPlaced = false;
            pipelinePlaced = false;
            foreach (DockPanelItem item in new DockPanelItem[] { lightItem, exposureItem, navigatorItem, layersItem, histogramItem, brushItem, noiseItem, oidnItem, pipelineItem })
            {
                if (dockSite.Items.Contains(item) && item.IsOpen)
                {
                    dockSite.Close(item);
                }
            }
            dockSite.Add(lightItem, DockSide.Left, 0);
            dockSite.Add(navigatorItem, DockSide.Right, 0);
            dockSite.Add(layersItem, DockSide.Right, 1);
        }

        private static string LayoutFile
        {
            get
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "magiview3", "layout.txt");
            }
        }

        // The activity bar: a button for each panel of the dock, lit while the panel is open
        private void BuildActivityBar()
        {
            activityBar.AddButton("layers", "Layers", Icons.Layers);
            activityBar.AddButton("lightgroups", "Light Groups", Icons.Light);
            activityBar.AddButton("exposure", "Exposure", Icons.Exposure);
            activityBar.AddButton("navigator", "Navigator", Icons.Navigator);
            activityBar.AddButton("histogram", "Histogram", Icons.Histogram);
            activityBar.AddButton("brush", "Brush", Icons.BrushTool);
            activityBar.AddButton("noiseaware", "Noise Aware", Icons.NoiseAware);
            activityBar.AddButton("denoise", "Denoise", Icons.Denoise);
            activityBar.AddButton("pipeline", "Pipeline", PipelinePanel.Icon);
            dockSite.LeftFlush = true;
            dockSite.SquareBodies = true;
            activityBar.Pressed += (object sender, ActivityPressedEventArgs e) => { TogglePanel(e.Id); };
            dockSite.LayoutChanged += (object sender, EventArgs e) => { RefreshActivityBar(); };
            RefreshActivityBar();
            RefreshActivityAvailability();
        }

        private void RefreshActivityBar()
        {
            activityBar.SetOpen("layers", dockSite.IsShown(layersItem));
            activityBar.SetOpen("lightgroups", dockSite.IsShown(lightItem));
            activityBar.SetOpen("exposure", dockSite.IsShown(exposureItem));
            activityBar.SetOpen("navigator", dockSite.IsShown(navigatorItem));
            activityBar.SetOpen("histogram", dockSite.IsShown(histogramItem));
            activityBar.SetOpen("brush", dockSite.IsShown(brushItem));
            activityBar.SetOpen("noiseaware", dockSite.IsShown(noiseItem));
            activityBar.SetOpen("denoise", dockSite.IsShown(oidnItem));
            activityBar.SetOpen("pipeline", dockSite.IsShown(pipelineItem));
        }

        // The buttons of the panels that the render shown has nothing to put in are dimmed, with the reason in their tips: Light Groups for a render that has
        // no light groups, Brush and Noise Aware for one that has no noise aware importance (the Exposure button is always there)
        private void RefreshActivityAvailability()
        {
            bool lights = current != null && current.Layers.Count > 1;
            bool noise = current != null && current.NoiseAware;
            activityBar.SetEnabled("lightgroups", lights, "Light Groups");
            activityBar.SetEnabled("brush", noise, "Brush");
            activityBar.SetEnabled("noiseaware", noise, "Noise Aware");
            exposurePanel.SetLinked(lights);
        }

        private void OnPanelMenu(object sender, RoutedEventArgs e)
        {
            TogglePanel((string)((SystemMenuItem)sender).Tag);
        }

        // The exposure, the temperature and the colours that are shown go to every render (the white point and the marks are of the window, not of a render)
        private void ApplyExposureToAllTabs()
        {
            double[] settings = exposurePanel.ViewSettings;
            foreach (RenderTabHeader header in tabs)
            {
                header.Tab.ViewSettings = (double[])settings.Clone();
            }
        }

        private DockPanelItem PanelOf(string id)
        {
            switch (id)
            {
                case "layers":
                    return layersItem;
                case "lightgroups":
                    return lightItem;
                case "exposure":
                    return exposureItem;
                case "navigator":
                    return navigatorItem;
                case "histogram":
                    return histogramItem;
                case "brush":
                    return brushItem;
                case "denoise":
                    return oidnItem;
                case "pipeline":
                    return pipelineItem;
                default:
                    return noiseItem;
            }
        }

        private void TogglePanel(string id)
        {
            // (a panel that is open but not to be seen, as a tab behind another or folded away to the edge, is brought forward: a press that closed it would show nothing)
            DockPanelItem panelItem = PanelOf(id);
            if (dockSite.IsOpen(panelItem) && !dockSite.IsShown(panelItem))
            {
                dockSite.Reveal(panelItem);
                return;
            }
            if (id == "histogram")
            {
                // (the first time it is opened it is a tab of the Navigator; after that it is opened where it was)
                dockSite.OpenWith(histogramItem, histogramPlaced ? null : navigatorItem);
                histogramPlaced = true;
                RefreshHistogram();
                return;
            }
            if (id == "exposure")
            {
                // (the first time, a tab beside the Light Groups where those are open, the Layers if not; after that where it was)
                if (dockSite.IsOpen(exposureItem))
                {
                    dockSite.Close(exposureItem);
                }
                else
                {
                    dockSite.OpenWith(exposureItem, exposurePlaced ? null : dockSite.IsOpen(lightItem) ? lightItem : layersItem);
                    exposurePlaced = true;
                }
                return;
            }
            if (id == "denoise")
            {
                // (the first time, a tab beside the Layers; after that it is opened where it was)
                if (dockSite.IsOpen(oidnItem))
                {
                    dockSite.Close(oidnItem);
                }
                else
                {
                    dockSite.OpenWith(oidnItem, oidnPlaced ? null : layersItem);
                    oidnPlaced = true;
                }
                return;
            }
            if (id == "pipeline")
            {
                // (the first time, a tab beside the Layers; after that it is opened where it was)
                if (dockSite.IsOpen(pipelineItem))
                {
                    dockSite.Close(pipelineItem);
                }
                else
                {
                    dockSite.OpenWith(pipelineItem, pipelinePlaced ? null : layersItem);
                    pipelinePlaced = true;
                }
                return;
            }
            if (id == "brush" || id == "noiseaware")
            {
                // (the first time, a tab beside the Layers; after that it is opened where it was)
                DockPanelItem item = id == "brush" ? brushItem : noiseItem;
                if (dockSite.IsOpen(item))
                {
                    dockSite.Close(item);
                }
                else
                {
                    bool placed = id == "brush" ? brushPlaced : noisePlaced;
                    dockSite.OpenWith(item, placed ? null : layersItem);
                    brushPlaced |= id == "brush";
                    noisePlaced |= id == "noiseaware";
                }
                return;
            }
            dockSite.Toggle(id == "layers" ? layersItem : id == "lightgroups" ? lightItem : navigatorItem);
        }

        // The rulers are along the top and the left of the film when they are on: the film, and the tools over it, move in to make room
        private bool rulersShown;
        private Thickness toolbarMargin;

        private void ShowRulers(bool on)
        {
            if (on == rulersShown)
            {
                return;
            }
            rulersShown = on;
            Visibility visibility = on ? Visibility.Visible : Visibility.Collapsed;
            rulerTop.Visibility = visibility;
            rulerLeft.Visibility = visibility;
            rulerCorner.Visibility = visibility;
            zoomPanel.Margin = on ? new Thickness(18, 18, 0, 0) : new Thickness(0);
            filmGround.Margin = zoomPanel.Margin;
            if (on)
            {
                toolbarMargin = imageToolbar.Margin;
                imageToolbar.Margin = new Thickness(toolbarMargin.Left + 18, toolbarMargin.Top + 18, toolbarMargin.Right, toolbarMargin.Bottom);
            }
            else
            {
                imageToolbar.Margin = toolbarMargin;
            }
        }

        // The View menu: the zoom of the film and the rulers
        private void OnViewMenuOpened(object sender, RoutedEventArgs e)
        {
            rulersMenu.IsChecked = rulersShown;
            checkerMenu.IsChecked = checkerShown;
        }

        // The transparency grid: behind a render that has transparent parts (a shadow catcher, a holdout), shown unless View > Transparency Grid is off
        private void SetCheckerboardScale()
        {
            // (the zoom 1 is a pixel of the image on a pixel of the screen: a unit of the window, which the squares are, is the scale of the screen in pixels)
            checkerboard.UnitsPerPixel = VisualTreeHelper.GetDpi(zoomPanel).DpiScaleX / Math.Max(1e-6, zoomPanel.ZoomFactor);
        }

        private bool checkerShown = true;
        private bool imageHasAlpha;

        private void OnCheckerMenu(object sender, RoutedEventArgs e)
        {
            checkerShown = !checkerShown;
            checkerboard.Shown = checkerShown;
            checkerboard.Visibility = imageHasAlpha ? Visibility.Visible : Visibility.Collapsed;
        }

        private void OnZoomInMenu(object sender, RoutedEventArgs e)
        {
            zoomPanel.ZoomIn();
        }

        private void OnZoomOutMenu(object sender, RoutedEventArgs e)
        {
            zoomPanel.ZoomOut();
        }

        private void OnFitMenu(object sender, RoutedEventArgs e)
        {
            zoomPanel.ZoomToFit();
        }

        private void OnActualSizeMenu(object sender, RoutedEventArgs e)
        {
            zoomPanel.Zoom100Percent();
        }

        private void OnBrowserSizeMenu(object sender, RoutedEventArgs e)
        {
            zoomPanel.ZoomToBrowserSize();
        }

        private void OnRulersMenu(object sender, RoutedEventArgs e)
        {
            ShowRulers(!rulersShown);
        }

        // The mark of the cursor on the rulers, in pixels of the image
        private void OnFilmMouseMove(object sender, System.Windows.Input.MouseEventArgs e)
        {
            if (!rulersShown || zoomPanel.ActualWidth <= 0 || zoomPanel.ActualHeight <= 0)
            {
                return;
            }
            Point at = e.GetPosition(zoomPanel);
            Rect view = zoomPanel.VisibleRect;
            rulerTop.Mark = view.X + at.X / zoomPanel.ActualWidth * view.Width;
            rulerLeft.Mark = view.Y + at.Y / zoomPanel.ActualHeight * view.Height;
        }

        private void OnWindowMenuOpened(object sender, RoutedEventArgs e)
        {
            layersMenu.IsChecked = dockSite.IsOpen(layersItem);
            lightMenu.IsChecked = dockSite.IsOpen(lightItem);
            exposureMenu.IsChecked = dockSite.IsOpen(exposureItem);
            navigatorMenu.IsChecked = dockSite.IsOpen(navigatorItem);
            histogramMenu.IsChecked = dockSite.IsOpen(histogramItem);
            brushMenu.IsChecked = dockSite.IsOpen(brushItem);
            noiseMenu.IsChecked = dockSite.IsOpen(noiseItem);
            denoiseMenu.IsChecked = dockSite.IsOpen(oidnItem);
            pipelineMenu.IsChecked = dockSite.IsOpen(pipelineItem);
        }

        // The histogram of the picture shown (when the panel is open: it is not counted for nothing)
        private void RefreshHistogram()
        {
            if (histogramItem.IsOpen && bitmap != null && pixels != null)
            {
                histogram.SetPixels(pixels, bitmap.PixelWidth, bitmap.PixelHeight);
            }
        }

        private void OnResetLayout(object sender, RoutedEventArgs e)
        {
            DefaultLayout();
        }

        // Another row of the Layers panel: the film shows that layer or channel
        private void OnChannelChosen(object sender, EventArgs e)
        {
            if (current != null && current.LatestImage != null)
            {
                ShowImage(current.LatestImage);
            }
        }

        // A setting of a light group has changed: the render process makes the image again, and the tab shows it when it comes
        private void OnLightGroupsChanged(object sender, EventArgs e)
        {
            if (current != null)
            {
                current.LayersChanged();
            }
        }

        // The image in the window: the layer or channel that the Layers panel has chosen at the exposure of the slider, and the small
        // pictures of the panels
        private void ShowImage(pbrt.Image image)
        {
            if (image == null || current == null)
            {
                return;
            }
            LightLayers layers = current.Layers;
            List<string> lightNames = new List<string>();
            if (layers.Count > 1)
            {
                for (int i = 0; i < layers.Count; ++i)
                {
                    lightNames.Add(layers[i].name);
                }
            }
            List<ChannelGroup> groups = ChannelModel.Groups(image, lightNames);
            // (the groups that no light is in are black: not listed)
            for (int i = groups.Count - 1; i >= 0; --i)
            {
                if (groups[i].IsLightGroup)
                {
                    int layer = layers.Index(groups[i].Name);
                    if (layers[layer].lights == 0)
                    {
                        groups.RemoveAt(i);
                    }
                }
            }
            if (current.Denoised != null)
            {
                // (the image that the Denoise panel made: a layer of its own, after those of the render)
                groups.Add(current.Denoised.Group());
            }
            // (the layers of the Pipeline panel come after it; the panel is told what it can be run on, which is not what it made)
            SetPipelineInputs(groups);
            if (current.PipelineLayers != null)
            {
                foreach (PipelineLayer layer in current.PipelineLayers)
                {
                    groups.Add(layer.Group());
                }
            }
            List<ChannelLayer> channelLayers = ChannelModel.Layers(groups);
            if (!noisePanel.ShowsLayers)
            {
                // (the importance layers are listed only where the window of the noise aware importance says so)
                channelLayers.RemoveAll((ChannelLayer layer) => layer.Title == "Importance");
            }
            if (!layersPanel.Has(channelLayers))
            {
                layersPanel.SetLayers(channelLayers);
            }
            if (current.ShowDenoisedNext)
            {
                // (a denoise has just finished for this render: its result is what is shown)
                current.ShowDenoisedNext = false;
                if (current.Denoised != null)
                {
                    layersPanel.SelectLayer(current.Denoised.Group().Title);
                }
            }
            lightPanel.SetLayers(layers);
            // (the Denoise panel: the progressive filter is there only where the render has the albedo and the normal)
            oidnPanel.SetAuxiliaryAvailable(groups.Exists((ChannelGroup g) => g.Name == "albedo" && g.Count == 3),
                                            groups.Exists((ChannelGroup g) => g.Name.Contains("normal") && g.Count == 3));
            RefreshActivityAvailability();
            float exposure = (float)(Math.Pow(2, lightPanel.Exposure) / exposurePanel.WhitePoint);
            ChannelGroup chosen = layersPanel.SelectedGroup;
            if (chosen == null)
            {
                return;
            }
            int width, height;
            float[] values = ChannelModel.Gather(image, chosen, 1, out width, out height);
            if (bitmap == null || bitmap.PixelWidth != width || bitmap.PixelHeight != height)
            {
                bitmap = new WriteableBitmap(width, height, 96, 96, PixelFormats.Pbgra32, null);
                pixels = new byte[4 * width * height];
                filmImage.Source = bitmap;
                navigator.Picture = bitmap;
            }
            float low, high;
            ViewMarks marks = new ViewMarks();
            marks.Highlights = exposurePanel.MarkHighlights;
            marks.Shadows = exposurePanel.MarkShadows;
            // (a render with the alpha layer has its colour premultiplied by alpha: the picture is made of the colour that is not, and then takes alpha back, so
            // the squares of the transparency grid show through where alpha is below 1)
            float[] alpha = null;
            if (chosen.Display == ChannelDisplay.Colour && chosen.ExternalData == null && ChannelModel.HasAlpha(image))
            {
                alpha = ChannelModel.GatherAlpha(image);
                if (alpha.Length != width * height)
                {
                    alpha = null;
                }
            }
            float[] mapped = values;
            if (alpha != null)
            {
                mapped = (float[])values.Clone();
                for (int i = 0; i < width * height; ++i)
                {
                    float opacity = alpha[i];
                    for (int c = 0; c < chosen.Count; ++c)
                    {
                        mapped[i * chosen.Count + c] = opacity > 0 ? values[i * chosen.Count + c] / opacity : 0;
                    }
                }
            }
            ChannelGroup shown = chosen;
            float shownExposure = exposure;
            float[] shownGain = lightPanel.Gain;
            if (exposurePanel.ViewEffect != null && chosen.Display == ChannelDisplay.Colour && chosen.Count == 3 && layersPanel.SelectedComponent < 0)
            {
                // (the view transform of the Exposure panel: the colour as the exposure, the gain and the white point leave it goes through the effect, which makes
                // light for the screen, and the picture takes the sRGB curve of that)
                mapped = ApplyViewTransform(mapped, width, height, exposure, shownGain);
                shown = new ChannelGroup(chosen.Name, chosen.Title, chosen.Channels, chosen.Components, ChannelDisplay.Colour01, chosen.IsComposite, chosen.IsLightGroup);
                shownExposure = 1;
                shownGain = null;
            }
            ChannelModel.Map(mapped, width * height, shown, layersPanel.SelectedComponent, shownExposure, pixels, out low, out high, shownGain, marks);
            if (alpha != null)
            {
                for (int i = 0; i < width * height; ++i)
                {
                    float opacity = Math.Min(Math.Max(alpha[i], 0f), 1f);
                    pixels[4 * i] = (byte)Math.Round(pixels[4 * i] * opacity);
                    pixels[4 * i + 1] = (byte)Math.Round(pixels[4 * i + 1] * opacity);
                    pixels[4 * i + 2] = (byte)Math.Round(pixels[4 * i + 2] * opacity);
                    pixels[4 * i + 3] = (byte)Math.Round(255f * opacity);
                }
            }
            imageHasAlpha = alpha != null;
            checkerboard.Shown = checkerShown;
            checkerboard.Visibility = imageHasAlpha ? Visibility.Visible : Visibility.Collapsed;
            double meanLuminance, clippedFraction, geometricMean;
            if (ChannelModel.Measure(values, width * height, chosen, exposure, lightPanel.Gain, out meanLuminance, out clippedFraction, out geometricMean))
            {
                exposurePanel.SetStatistics(meanLuminance, clippedFraction);
            }
            else
            {
                exposurePanel.SetStatistics(double.NaN, double.NaN);
            }
            bitmap.WritePixels(new Int32Rect(0, 0, width, height), pixels, 4 * width, 0);
            RefreshHistogram();
            if (chosen.Display == ChannelDisplay.Range || chosen.Display == ChannelDisplay.Signed)
            {
                layersPanel.SetInfo(string.Format(CultureInfo.InvariantCulture, "{0}: black {1:G4}, white {2:G4}", chosen.Title, low, high));
            }
            else
            {
                layersPanel.SetInfo(chosen.Title);
            }
            ShowThumbnails(image, groups, exposure);
        }

        // The Denoise button: the colour of the image as it is now (and its albedo and normal, where it has them and the panel says to use them) is
        // copied, and Open Image Denoise makes the denoised image from the copy on another thread. The render is paused for it if the panel says so,
        // and goes on afterwards; the denoised image becomes the Denoised layer of the tab.
        private void OnDenoiseRequested(object sender, EventArgs e)
        {
            RenderTab tab = current;
            if (tab == null || tab.LatestImage == null || denoising)
            {
                oidnPanel.SetStatus("There is no image to denoise yet.");
                return;
            }
            pbrt.Image image = tab.LatestImage;
            if (oidnPanel.MethodIndex != 0)
            {
                DenoiseStatistically(tab, image);
                return;
            }
            List<ChannelGroup> groups = ChannelModel.Groups(image, new string[0]);
            ChannelGroup colourGroup = groups.Find((ChannelGroup g) => g.IsComposite && g.Count == 3);
            ChannelGroup albedoGroup = oidnPanel.UseAlbedo ? groups.Find((ChannelGroup g) => g.Name == "albedo" && g.Count == 3) : null;
            ChannelGroup normalGroup = oidnPanel.UseNormal && albedoGroup != null ? groups.Find((ChannelGroup g) => g.Name.Contains("normal") && g.Count == 3) : null;
            if (colourGroup == null)
            {
                oidnPanel.SetStatus("The image has no colour to denoise.");
                return;
            }
            // (the copies of the numbers of the image, at the full size: the render goes on changing the image after this)
            int width, height, w2, h2;
            float[] colour = ChannelModel.Gather(image, colourGroup, 1, out width, out height);
            float[] albedo = albedoGroup != null ? ChannelModel.Gather(image, albedoGroup, 1, out w2, out h2) : null;
            float[] normal = normalGroup != null ? ChannelModel.Gather(image, normalGroup, 1, out w2, out h2) : null;
            bool hdr = oidnPanel.Hdr;
            bool cleanAux = oidnPanel.CleanAux;
            // (progressive denoising: the film records the variance of the mean of each pixel, the Variance layer)
            bool progressive = oidnPanel.Progressive;
            float[] variance = null;
            if (progressive)
            {
                ChannelGroup varianceGroup = groups.Find((ChannelGroup g) => g.Name == "Variance" && g.Count == 3);
                if (albedo == null || normal == null)
                {
                    oidnPanel.SetStatus("Progressive denoising needs the albedo and the normal layers.");
                    return;
                }
                if (varianceGroup == null)
                {
                    oidnPanel.SetStatus("Progressive denoising needs a render with the variance of its pixels.");
                    return;
                }
                variance = ChannelModel.Gather(image, varianceGroup, 1, out w2, out h2);
                bool any = false;
                for (int i = 0; i < variance.Length; ++i)
                {
                    any |= variance[i] > 0;
                }
                if (!any)
                {
                    oidnPanel.SetStatus("This render has no variance per pixel (a Markov chain render, mlt, has none): progressive denoising cannot be used.");
                    return;
                }
            }
            int errorRuns = oidnPanel.ErrorEstimateRuns;
            Oidn.Quality quality = oidnPanel.QualityIndex == 0 ? Oidn.Quality.High : (oidnPanel.QualityIndex == 1 ? Oidn.Quality.Balanced : Oidn.Quality.Fast);
            bool resume = oidnPanel.PauseRender && tab.IsActive && tab.State == RenderState.Rendering;
            if (resume)
            {
                tab.Pause();
            }
            denoising = true;
            oidnPanel.SetBusy(true);
            string inputs = "colour" + (albedo != null ? ", albedo" : "") + (normal != null ? ", normal" : "") + (progressive ? ", progressive" : "");
            oidnPanel.SetStatus("Denoising (" + inputs + ")...");
            System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
            System.Threading.Tasks.Task.Run(() =>
            {
                try
                {
                    Func<double, bool> report = (double fraction) =>
                    {
                        Dispatcher.BeginInvoke(new Action(() => oidnPanel.SetProgress(fraction)));
                        return true;
                    };
                    float[] result = progressive
                        ? Oidn.ProgressiveDenoiser.Denoise(colour, albedo, normal, variance, width, height, hdr, quality, cleanAux, errorRuns, report)
                        : Oidn.OidnDenoiser.Denoise(colour, albedo, normal, width, height, hdr, quality, cleanAux, report);
                    return new KeyValuePair<float[], string>(result, null);
                }
                catch (Exception ex)
                {
                    return new KeyValuePair<float[], string>(null, ex.Message);
                }
            }).ContinueWith((System.Threading.Tasks.Task<KeyValuePair<float[], string>> done) =>
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    denoising = false;
                    oidnPanel.SetBusy(false);
                    if (resume)
                    {
                        tab.Resume();
                    }
                    if (done.Result.Key == null)
                    {
                        oidnPanel.SetStatus("Denoising failed: " + done.Result.Value);
                        App.Log("denoise: " + done.Result.Value);
                        return;
                    }
                    tab.Denoised = new DenoisedImage(done.Result.Key, width, height);
                    tab.ShowDenoisedNext = true;
                    oidnPanel.SetStatus(string.Format(CultureInfo.InvariantCulture, "Denoised in {0:F1} s ({1}).", watch.Elapsed.TotalSeconds, inputs));
                    if (tab == current && tab.LatestImage != null)
                    {
                        ShowImage(tab.LatestImage);
                    }
                }));
            });
        }

        // The statistical denoisers (StatER 2025, StatMC 2024) of the Denoise panel: the numbers of the image (the film, the guides and the moments of the samples)
        // are copied here, on the window's thread, and the denoiser works from the copy on another thread, as the filter of Open Image Denoise does
        // The progress callback of one stage of a denoise that has several: the fraction of the stage maps to from..to of the bar of the Denoise panel
        private Func<double, bool> StageProgress(double from, double to)
        {
            return (double fraction) =>
            {
                Dispatcher.BeginInvoke(new Action(() => oidnPanel.SetProgress(from + (to - from) * fraction)));
                return true;
            };
        }

        private void DenoiseStatistically(RenderTab tab, pbrt.Image image)
        {
            if (!pbrt.StatImageDenoiser.HasMoments(image))
            {
                oidnPanel.SetStatus("This render has no moments of its samples (the \"stat_moments\" layers: a film to an EXR file has them unless \"bool statmoments\" is false).");
                return;
            }
            pbrt.StatDenoiseMethod method = oidnPanel.MethodIndex == 2 ? pbrt.StatDenoiseMethod.StatMC2024 : pbrt.StatDenoiseMethod.StatER2025;
            // (Open Image Denoise first, and its image guides the weights of the statistical denoiser: the result is a weighted average of the noisy pixels)
            bool guidedByOidn = oidnPanel.MethodIndex == 3;
            bool progressiveStage = oidnPanel.StatProgressive;
            // (the albedo and the normal are free of noise: Open Image Denoise uses its model for such, in its guide pass and in the progressive stage)
            bool cleanAuxiliary = oidnPanel.StatCleanAux;
            if (method == pbrt.StatDenoiseMethod.StatER2025 && pbrt.StatImageDenoiser.MomentLambdas(image).Length < 2)
            {
                oidnPanel.SetStatus("StatER needs the moments of a Box-Cox transform: the film's \"statlambdas\" has none.");
                return;
            }
            List<ChannelGroup> groups = ChannelModel.Groups(image, new string[0]);
            bool hasAlbedo = groups.Exists((ChannelGroup g) => g.Name == "albedo" && g.Count == 3);
            bool hasNormal = groups.Exists((ChannelGroup g) => g.Name == "geometry_normal" && g.Count == 3);
            bool useAlbedo = oidnPanel.StatUseAlbedo && hasAlbedo;
            bool useNormal = oidnPanel.StatUseNormal && hasNormal;
            pbrt.StatImageDenoiser.Input input = pbrt.StatImageDenoiser.Read(image, useAlbedo, useNormal);
            pbrt.StatDenoiserSettings settings = new pbrt.StatDenoiserSettings();
            settings.Radius = oidnPanel.StatRadius;
            settings.AlbedoSigma = oidnPanel.StatAlbedoSigma;
            settings.NormalSigma = oidnPanel.StatNormalSigma;
            int width = input.Moments.Width;
            int height = input.Moments.Height;
            bool resume = oidnPanel.PauseRender && tab.IsActive && tab.State == RenderState.Rendering;
            if (resume)
            {
                tab.Pause();
            }
            denoising = true;
            oidnPanel.SetBusy(true);
            if (progressiveStage && (input.Albedo == null || input.Normal == null))
            {
                oidnPanel.SetStatus("Progressive denoising needs the albedo and the normal layers.");
                return;
            }
            string inputs = (guidedByOidn ? "Open Image Denoise + StatER" + (progressiveStage ? " + progressive" : "") + (cleanAuxiliary ? ", noise free auxiliaries" : "") : (method == pbrt.StatDenoiseMethod.StatER2025 ? "StatER" : "StatMC")) + ", colour" + (useAlbedo ? ", albedo" : "") + (useNormal ? ", normal" : "");
            oidnPanel.SetStatus("Denoising (" + inputs + ")...");
            System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
            System.Threading.Tasks.Task.Run(() =>
            {
                try
                {
                    // (one bar for the stages: Open Image Denoise first, then the weights of the statistical denoiser, which take the longest, then the progressive mix)
                    double oidnShare = guidedByOidn ? 0.08 : 0.0;
                    double progressiveShare = progressiveStage ? 0.1 : 0.0;
                    if (guidedByOidn)
                    {
                        // (the normal needs the albedo, as in the filter's own panel)
                        input.ColourGuide = Oidn.OidnDenoiser.Denoise(input.Film, input.Albedo, input.Albedo != null ? input.Normal : null, width, height, true, Oidn.Quality.High, cleanAuxiliary,
                                                                      StageProgress(0.0, oidnShare));
                    }
                    pbrt.StatImageDenoiser.Result statistical = pbrt.StatImageDenoiser.DenoiseWithVariance(input, method, settings, StageProgress(oidnShare, 1.0 - progressiveShare));
                    if (progressiveStage)
                    {
                        // (the statistical result is the render that Open Image Denoise is mixed into, with the variance of its mean from the weights of StatER)
                        float[] mixed = Oidn.ProgressiveDenoiser.Denoise(statistical.Film, input.Albedo, input.Normal, statistical.VarianceOfMean, width, height, true,
                                                                         Oidn.Quality.High, cleanAuxiliary, 4, StageProgress(1.0 - progressiveShare, 1.0));
                        return new KeyValuePair<float[], string>(mixed, null);
                    }
                    return new KeyValuePair<float[], string>(statistical.Film, null);
                }
                catch (Exception ex)
                {
                    return new KeyValuePair<float[], string>(null, ex.Message);
                }
            }).ContinueWith((System.Threading.Tasks.Task<KeyValuePair<float[], string>> done) =>
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    denoising = false;
                    oidnPanel.SetBusy(false);
                    if (resume)
                    {
                        tab.Resume();
                    }
                    if (done.Result.Key == null)
                    {
                        oidnPanel.SetStatus("Denoising failed: " + done.Result.Value);
                        App.Log("denoise: " + done.Result.Value);
                        return;
                    }
                    tab.Denoised = new DenoisedImage(done.Result.Key, width, height);
                    tab.ShowDenoisedNext = true;
                    oidnPanel.SetStatus(string.Format(CultureInfo.InvariantCulture, "Denoised in {0:F1} s ({1}).", watch.Elapsed.TotalSeconds, inputs));
                    if (tab == current && tab.LatestImage != null)
                    {
                        ShowImage(tab.LatestImage);
                    }
                }));
            });
        }

        // The colour layers that the Pipeline panel can be run on (not what it made): their names and titles
        private void SetPipelineInputs(List<ChannelGroup> groups)
        {
            List<string> names = new List<string>();
            List<string> titles = new List<string>();
            foreach (ChannelGroup group in groups)
            {
                if (!group.IsComposite && group.Count == 3 && (group.Display == ChannelDisplay.Colour || group.Display == ChannelDisplay.Colour01))
                {
                    names.Add(group.Name);
                    titles.Add(group.Title);
                }
            }
            pipelinePanel.SetInputs(names, titles);
            pipelinePanel.SetAvailable(current != null && current.LatestImage != null && !pipelineRunning);
        }

        // The picture through the view transform of the Exposure panel: the values times the exposure and the gain of each colour, then the effect on a copy
        private float[] ApplyViewTransform(float[] values, int width, int height, float exposure, float[] gain)
        {
            PipelineImage input = new PipelineImage(width, height);
            for (int i = 0; i < width * height; ++i)
            {
                for (int c = 0; c < 3; ++c)
                {
                    input.Pixels[i * 3 + c] = values[i * 3 + c] * exposure * (gain != null ? gain[c] : 1);
                }
            }
            try
            {
                PipelineImage output = exposurePanel.ViewEffect.Apply(input, exposurePanel.ViewValues, new PipelineContext());
                return output.Pixels;
            }
            catch (Exception ex)
            {
                App.Log("view transform: " + ex.Message);
                return input.Pixels;
            }
        }

        // The Run button of the Pipeline panel: the layer that the panel says is copied, and the stack is run on the copy on another thread, with the
        // render going on; the result becomes the layers of the tab (one, or one for each effect)
        private void OnPipelineRequested(object sender, EventArgs e)
        {
            RenderTab tab = current;
            if (tab == null || tab.LatestImage == null)
            {
                pipelinePanel.SetStatus("There is no image to run on yet.");
                return;
            }
            if (pipelineRunning)
            {
                pipelineRunAgain = true;
                return;
            }
            pbrt.Image image = tab.LatestImage;
            List<ChannelGroup> groups = ChannelModel.Groups(image, new string[0]);
            string inputName = pipelinePanel.InputName;
            ChannelGroup input = groups.Find((ChannelGroup g) => g.Name == inputName && g.Count == 3);
            if (input == null && tab.Denoised != null && inputName == "oidn")
            {
                input = tab.Denoised.Group();
            }
            if (input == null)
            {
                pipelinePanel.SetStatus("The image has no such layer.");
                return;
            }
            int width, height;
            float[] values = ChannelModel.Gather(image, input, 1, out width, out height);
            PipelineImage source = new PipelineImage(width, height);
            Array.Copy(values, source.Pixels, Math.Min(values.Length, source.Pixels.Length));
            // The irradiance that the contour lines are drawn on: the light that arrives at the surface, which is the colour over the albedo (the colour itself where the
            // albedo is zero: a light, the sky). It is taken before the exposure of the viewer is put in
            ChannelGroup albedoGroup = groups.Find((ChannelGroup g) => g.Name == "albedo" && g.Count == 3);
            source.Irradiance = (float[])source.Pixels.Clone();
            if (albedoGroup != null)
            {
                int albedoWidth, albedoHeight;
                float[] albedoValues = ChannelModel.Gather(image, albedoGroup, 1, out albedoWidth, out albedoHeight);
                if (albedoValues.Length == source.Irradiance.Length)
                {
                    for (int i = 0; i < source.Irradiance.Length; ++i)
                    {
                        if (albedoValues[i] > 0.02f)
                        {
                            source.Irradiance[i] = source.Pixels[i] / albedoValues[i];
                        }
                    }
                }
            }
            // The viewer shows a layer of the pipeline without its exposure, so the exposure, the gain of the colours and the white point that the image is shown with go into
            // the pixels here; the result is then as bright as the picture that was run on
            if (input.IsComposite && input.Display == ChannelDisplay.Colour)
            {
                float viewExposure = (float)(Math.Pow(2, lightPanel.Exposure) / exposurePanel.WhitePoint);
                float[] viewGain = lightPanel.Gain;
                for (int i = 0; i < source.Pixels.Length; ++i)
                {
                    source.Pixels[i] *= viewExposure * (viewGain != null ? viewGain[i % 3] : 1.0f);
                }
            }
            if (input.IsComposite && ChannelModel.HasAlpha(image))
            {
                float[] alpha = ChannelModel.GatherAlpha(image);
                if (alpha.Length == width * height)
                {
                    source.Alpha = alpha;
                }
            }
            ChannelGroup depthGroup = groups.Find((ChannelGroup g) => g.Name == "depth" && g.Count == 1);
            if (depthGroup != null)
            {
                int depthWidth, depthHeight;
                float[] depth = ChannelModel.Gather(image, depthGroup, 1, out depthWidth, out depthHeight);
                if (depth.Length == width * height)
                {
                    source.Depth = depth;
                }
            }
            List<EffectStep> steps = new List<EffectStep>();
            foreach (EffectStep step in pipelinePanel.Steps)
            {
                EffectStep copy = new EffectStep();
                copy.Effect = step.Effect;
                copy.Values = step.Values.Clone();
                copy.Enabled = step.Enabled;
                steps.Add(copy);
            }
            bool perEffect = pipelinePanel.LayerPerEffect;
            bool encoded = pipelinePanel.ResultIsEncoded;
            pipelineRunning = true;
            pipelinePanel.SetBusy(true);
            pipelinePanel.SetStatus("Running...");
            System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
            System.Threading.Tasks.Task.Run(() =>
            {
                List<PipelineLayer> made = new List<PipelineLayer>();
                try
                {
                    if (perEffect)
                    {
                        List<KeyValuePair<string, PipelineImage>> layers = EffectStack.RunLayers(source, steps);
                        for (int i = 0; i < layers.Count; ++i)
                        {
                            made.Add(new PipelineLayer("pipeline" + (i + 1), "Pipeline " + (i + 1) + ": " + layers[i].Key, layers[i].Value.Pixels, layers[i].Value.Width, layers[i].Value.Height, encoded));
                        }
                    }
                    else
                    {
                        PipelineImage result = EffectStack.Run(source, steps);
                        made.Add(new PipelineLayer("pipeline", "Pipeline", result.Pixels, result.Width, result.Height, encoded));
                    }
                    return new KeyValuePair<List<PipelineLayer>, string>(made, null);
                }
                catch (Exception ex)
                {
                    return new KeyValuePair<List<PipelineLayer>, string>(null, ex.Message);
                }
            }).ContinueWith((System.Threading.Tasks.Task<KeyValuePair<List<PipelineLayer>, string>> done) =>
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    pipelineRunning = false;
                    pipelinePanel.SetBusy(false);
                    if (done.Result.Key == null)
                    {
                        pipelinePanel.SetStatus("The pipeline failed: " + done.Result.Value);
                        App.Log("pipeline: " + done.Result.Value);
                        return;
                    }
                    tab.PipelineLayers = done.Result.Key.Count > 0 ? done.Result.Key : null;
                    pipelinePanel.SetStatus(string.Format(CultureInfo.InvariantCulture, "Done in {0:F2} s ({1} layer{2}).", watch.Elapsed.TotalSeconds, done.Result.Key.Count, done.Result.Key.Count == 1 ? "" : "s"));
                    if (tab == current && tab.LatestImage != null)
                    {
                        ShowImage(tab.LatestImage);
                    }
                    if (pipelineRunAgain)
                    {
                        pipelineRunAgain = false;
                        OnPipelineRequested(this, EventArgs.Empty);
                    }
                }));
            });
        }

        // The small picture of each row of the Layers panel (a layer, or a channel of it) and of each light group
        private void ShowThumbnails(pbrt.Image image, List<ChannelGroup> groups, float exposure)
        {
            int step = Math.Max(1, image.Resolution().x / ThumbnailWidth);
            ChannelGroup gathered = null;
            float[] values = null;
            int width = 0, height = 0;
            for (int row = 0; row < layersPanel.RowCount; ++row)
            {
                ChannelGroup group = layersPanel.RowGroup(row);
                if (group != gathered)
                {
                    values = ChannelModel.Gather(image, group, step, out width, out height);
                    gathered = group;
                }
                byte[] small = new byte[4 * width * height];
                float low, high;
                ChannelModel.Map(values, width * height, group, layersPanel.RowComponent(row), exposure, small, out low, out high, lightPanel.Gain);
                layersPanel.SetThumbnail(row, width, height, small);
            }
            LightLayers layers = current.Layers;
            for (int layer = 0; layer < layers.Count; ++layer)
            {
                // (a scene of one light group has no channels of groups: the colour is its picture)
                ChannelGroup match = null;
                foreach (ChannelGroup group in groups)
                {
                    if (layers.Count == 1 ? group.IsComposite : group.IsLightGroup && group.Name == layers[layer].name)
                    {
                        match = group;
                    }
                }
                if (match == null)
                {
                    continue;
                }
                float[] layerValues = ChannelModel.Gather(image, match, step, out width, out height);
                byte[] small = new byte[4 * width * height];
                float low, high;
                ChannelModel.Map(layerValues, width * height, match, -1, exposure, small, out low, out high, lightPanel.Gain);
                lightPanel.SetThumbnail(layer, width, height, small);
            }
        }

        // The keys of Photoshop: Ctrl 0 fits, Ctrl 1 is 100%, Ctrl 2 is the 100% of a browser, Ctrl + and Ctrl - go a zoom level in and out; H, Z and M choose
        // what the left button does and the arrows move the image (not while a number is being typed)
        private void OnPreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
        {
            System.Windows.Input.Key key = e.Key;
            if (zoomPanel.IsBuildingSelection && !(e.OriginalSource is TextBox))
            {
                // (the piecewise selection that is half made: Enter closes it, Escape drops it)
                if (key == System.Windows.Input.Key.Enter || key == System.Windows.Input.Key.Return)
                {
                    zoomPanel.CommitPolygon();
                    e.Handled = true;
                    return;
                }
                if (key == System.Windows.Input.Key.Escape)
                {
                    zoomPanel.CancelSelection();
                    e.Handled = true;
                    return;
                }
            }
            if (System.Windows.Input.Keyboard.Modifiers == (System.Windows.Input.ModifierKeys.Control | System.Windows.Input.ModifierKeys.Shift) && key == System.Windows.Input.Key.R && !(e.OriginalSource is TextBox))
            {
                exposurePanel.ResetAll();
                e.Handled = true;
                return;
            }
            if (System.Windows.Input.Keyboard.Modifiers == (System.Windows.Input.ModifierKeys.Control | System.Windows.Input.ModifierKeys.Shift) && key == System.Windows.Input.Key.I && !(e.OriginalSource is TextBox))
            {
                ChangeSelection(true);
                e.Handled = true;
                return;
            }
            if (System.Windows.Input.Keyboard.Modifiers == System.Windows.Input.ModifierKeys.Shift && (key == System.Windows.Input.Key.OemOpenBrackets || key == System.Windows.Input.Key.OemCloseBrackets) && !(e.OriginalSource is TextBox))
            {
                imageToolbar.Options.ChangeHardness(key == System.Windows.Input.Key.OemOpenBrackets ? -10 : 10);
                e.Handled = true;
                return;
            }
            if (System.Windows.Input.Keyboard.Modifiers == System.Windows.Input.ModifierKeys.Shift && key == System.Windows.Input.Key.S && !(e.OriginalSource is TextBox))
            {
                imageToolbar.CycleShape();
                e.Handled = true;
                return;
            }
            if (System.Windows.Input.Keyboard.Modifiers == System.Windows.Input.ModifierKeys.Control)
            {
                if (key == System.Windows.Input.Key.D0 || key == System.Windows.Input.Key.NumPad0)
                {
                    zoomPanel.ZoomToFit();
                }
                else if (key == System.Windows.Input.Key.D1 || key == System.Windows.Input.Key.NumPad1)
                {
                    zoomPanel.Zoom100Percent();
                }
                else if (key == System.Windows.Input.Key.D2 || key == System.Windows.Input.Key.NumPad2)
                {
                    zoomPanel.ZoomToBrowserSize();
                }
                else if (key == System.Windows.Input.Key.D && !(e.OriginalSource is TextBox))
                {
                    ChangeSelection(false);
                    e.Handled = true;
                }
                else if (key == System.Windows.Input.Key.A && !(e.OriginalSource is TextBox))
                {
                    SelectAll();
                    e.Handled = true;
                }
                else if (key == System.Windows.Input.Key.W)
                {
                    RenderTabHeader open = HeaderOf(current);
                    if (open != null)
                    {
                        OnTabClosed(open, EventArgs.Empty);
                    }
                    e.Handled = true;
                }
                else if (key == System.Windows.Input.Key.O)
                {
                    OnOpen(null, null);
                }
                else if (key == System.Windows.Input.Key.R)
                {
                    ShowRulers(!rulersShown);
                }
                else if (key == System.Windows.Input.Key.S)
                {
                    OnSave(null, null);
                }
                else if (key == System.Windows.Input.Key.C && !(e.OriginalSource is TextBox))
                {
                    CopyImage();
                }
                else if (key == System.Windows.Input.Key.OemPlus || key == System.Windows.Input.Key.Add)
                {
                    zoomPanel.ZoomIn();
                }
                else if (key == System.Windows.Input.Key.OemMinus || key == System.Windows.Input.Key.Subtract)
                {
                    zoomPanel.ZoomOut();
                }
                else
                {
                    return;
                }
            }
            else if (System.Windows.Input.Keyboard.Modifiers == System.Windows.Input.ModifierKeys.None && !(e.OriginalSource is TextBox))
            {
                if (key == System.Windows.Input.Key.H)
                {
                    imageToolbar.Mode = ZoomPanelMode.Move;
                }
                else if (key == System.Windows.Input.Key.Z)
                {
                    imageToolbar.Mode = ZoomPanelMode.Zoom;
                }
                else if (key == System.Windows.Input.Key.M)
                {
                    imageToolbar.Mode = ZoomPanelMode.Rectangle;
                }
                else if (key == System.Windows.Input.Key.B)
                {
                    imageToolbar.Mode = ZoomPanelMode.Paint;
                }
                else if (key == System.Windows.Input.Key.E)
                {
                    imageToolbar.Mode = ZoomPanelMode.Erase;
                }
                else if (key == System.Windows.Input.Key.S)
                {
                    imageToolbar.Mode = ZoomPanelMode.Select;
                }
                else if (key == System.Windows.Input.Key.W)
                {
                    imageToolbar.Mode = ZoomPanelMode.Wand;
                }
                else if (key == System.Windows.Input.Key.G)
                {
                    imageToolbar.Mode = ZoomPanelMode.Bucket;
                }
                else if (key == System.Windows.Input.Key.OemOpenBrackets)
                {
                    imageToolbar.Options.GrowBrush(0.8);
                }
                else if (key == System.Windows.Input.Key.OemCloseBrackets)
                {
                    imageToolbar.Options.GrowBrush(1.25);
                }
                else if (key == System.Windows.Input.Key.Left)
                {
                    zoomPanel.MoveBy(120, 0);
                }
                else if (key == System.Windows.Input.Key.Right)
                {
                    zoomPanel.MoveBy(-120, 0);
                }
                else if (key == System.Windows.Input.Key.Up)
                {
                    zoomPanel.MoveBy(0, 120);
                }
                else if (key == System.Windows.Input.Key.Down)
                {
                    zoomPanel.MoveBy(0, -120);
                }
                else
                {
                    return;
                }
            }
            else
            {
                return;
            }
            e.Handled = true;
        }

        private void OnClosing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            statusTimer.Stop();
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(LayoutFile));
                File.WriteAllText(LayoutFile, dockSite.SaveLayout());
            }
            catch (Exception)
            {
                // (a layout that cannot be kept is not worth stopping the window from closing for)
            }
            // (every render process is ended)
            foreach (RenderTabHeader header in tabs)
            {
                header.Tab.Close();
            }
        }

        // The tab of a render
        private RenderTabHeader HeaderOf(RenderTab tab)
        {
            foreach (RenderTabHeader header in tabs)
            {
                if (header.Tab == tab)
                {
                    return header;
                }
            }
            return null;
        }

        // The button at the right of the strip that lists all the tabs, shown while they do not fit
        private void MakeTabList()
        {
            IconButton list = new IconButton(Icons.Chevron, "All Renders", 24);
            list.Click += OnTabList;
            tabListHost.Child = list;
            EventHandler overflow = (object sender, EventArgs e) =>
            {
                tabListHost.Visibility = tabStrip.IsOverflowing || pinnedStrip.IsOverflowing ? Visibility.Visible : Visibility.Collapsed;
            };
            tabStrip.OverflowChanged += overflow;
            pinnedStrip.OverflowChanged += overflow;
        }

        private void OnTabList(object sender, EventArgs e)
        {
            ContextMenu menu = ThemedMenu.Create();
            foreach (RenderTabHeader header in tabs)
            {
                RenderTabHeader shown = header;
                MenuItem entry = ThemedMenu.Entry(header.Tab.Title.Replace("_", "__"), null, "", true, () => SelectTab(shown));
                System.Windows.Shapes.Ellipse dot = new System.Windows.Shapes.Ellipse();
                dot.Width = 8;
                dot.Height = 8;
                dot.Fill = header.StateBrush;
                entry.Icon = dot;
                if (header.Tab == current)
                {
                    entry.FontWeight = FontWeights.SemiBold;
                }
                menu.Items.Add(entry);
            }
            menu.PlacementTarget = tabListHost;
            menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
            menu.IsOpen = true;
        }

        // The menu of the film, made as it is opened: the image is copied or saved, the view fitted or set to 100%, and the folder of the scene shown
        private void OnFilmMenuOpening(object sender, ContextMenuEventArgs e)
        {
            RenderTab tab = current;
            bool hasImage = tab != null && tab.LatestImage != null;
            ContextMenu menu = ThemedMenu.Create();
            // The right button inside the selection (with a tool of the importance mask): what can be done with it comes first, as in Photoshop
            bool masks = zoomPanel.ZoomMode == ZoomPanelMode.Select || zoomPanel.ZoomMode == ZoomPanelMode.Wand || zoomPanel.ZoomMode == ZoomPanelMode.Bucket || zoomPanel.ZoomMode == ZoomPanelMode.Paint || zoomPanel.ZoomMode == ZoomPanelMode.Erase;
            bool inside = masks && tab != null && tab.Mask != null && e.CursorLeft >= 0 && InsideSelection(Mouse.GetPosition(zoomPanel));
            if (inside)
            {
                menu.Items.Add(ThemedMenu.Entry("_Fill with the Brush Intensity", Icons.FillSelection, "", true, () => FillMask(imageToolbar.Options.Intensity, false)));
                menu.Items.Add(ThemedMenu.Entry("_Erase the Mask in the Selection", Icons.EraserTool, "", true, () => FillMask(0, false)));
                menu.Items.Add(ThemedMenu.Line());
                menu.Items.Add(ThemedMenu.Entry("Select _Inverse", Icons.InvertSelection, "Ctrl+Shift+I", true, () => ChangeSelection(true)));
                menu.Items.Add(ThemedMenu.Entry("_Deselect", Icons.DeselectRegion, "Ctrl+D", true, () => ChangeSelection(false)));
                menu.Items.Add(ThemedMenu.Line());
            }
            menu.Items.Add(ThemedMenu.Entry("Copy _Image", Icons.Copy, "Ctrl+C", hasImage, () => CopyImage()));
            menu.Items.Add(ThemedMenu.Entry("_Save Image...", Icons.Save, "Ctrl+S", hasImage, () => OnSave(null, null),
                                            new SolidColorBrush(Color.FromRgb(0x00, 0x78, 0xD4)), false));
            menu.Items.Add(ThemedMenu.Line());
            menu.Items.Add(ThemedMenu.Entry("Zoom _In", Icons.Plus, "Ctrl++", hasImage, () => zoomPanel.ZoomIn()));
            menu.Items.Add(ThemedMenu.Entry("Zoom _Out", Icons.Minus, "Ctrl+-", hasImage, () => zoomPanel.ZoomOut()));
            menu.Items.Add(ThemedMenu.Entry("_Fit to Window", Icons.Fit, "Ctrl+0", hasImage, () => zoomPanel.ZoomToFit()));
            menu.Items.Add(ThemedMenu.Entry("_Actual Size", Icons.ActualSize, "Ctrl+1", hasImage, () => zoomPanel.Zoom100Percent()));
            menu.Items.Add(ThemedMenu.Entry("_Browser Size", Icons.BrowserSize, "Ctrl+2", hasImage, () => zoomPanel.ZoomToBrowserSize()));
            menu.Items.Add(ThemedMenu.Line());
            menu.Items.Add(ThemedMenu.Entry("Open in File _Explorer", Icons.OpenInExplorer, "", tab != null && tab.SceneFile != null && File.Exists(tab.SceneFile), () =>
            {
                System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + tab.SceneFile + "\"");
            }));
            // (opened here, at the pointer: handing it to the ContextMenu property while the event is under way shows the menu of the click before)
            zoomPanel.ContextMenu = menu;
            menu.PlacementTarget = zoomPanel;
            menu.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;
            menu.IsOpen = true;
            e.Handled = true;
        }

        // The menu of a tab, made as it is opened (what can be done depends on the render)
        private void OnTabMenuOpening(object sender, ContextMenuEventArgs e)
        {
            RenderTabHeader header = (RenderTabHeader)sender;
            RenderTab tab = header.Tab;
            int place = tabs.IndexOf(header);
            ContextMenu menu = ThemedMenu.Create();
            // (a render is acted on as the toolbar does: the tab is the one that is shown first)
            menu.Items.Add(ThemedMenu.Entry(tab.IsActive ? (tab.IsPaused ? "_Resume" : "_Pause") : "_Start", tab.IsActive && !tab.IsPaused ? Icons.Pause : Icons.Play, "", !tab.IsStopping, () =>
            {
                SelectTab(header);
                OnStartPause(null, null);
            }, new SolidColorBrush(Color.FromRgb(0x2E, 0x9B, 0x3E)), true));
            menu.Items.Add(ThemedMenu.Entry("S_top", Icons.Stop, "", tab.IsActive && !tab.IsStopping, () =>
            {
                SelectTab(header);
                OnStop(null, null);
            }, new SolidColorBrush(Color.FromRgb(0xD1, 0x34, 0x38)), true));
            menu.Items.Add(ThemedMenu.Line());
            menu.Items.Add(ThemedMenu.Entry("_Save Image...", Icons.Save, "Ctrl+S", tab.LatestImage != null, () =>
            {
                SelectTab(header);
                OnSave(null, null);
            }, new SolidColorBrush(Color.FromRgb(0x00, 0x78, 0xD4)), false));
            menu.Items.Add(ThemedMenu.Entry("Copy _Image", Icons.Copy, "Ctrl+C", tab.LatestImage != null, () =>
            {
                SelectTab(header);
                CopyImage();
            }));
            menu.Items.Add(ThemedMenu.Line());
            menu.Items.Add(ThemedMenu.Entry("_Close", Icons.Close, "Ctrl+W", true, () => OnTabClosed(header, EventArgs.Empty)));
            menu.Items.Add(ThemedMenu.Entry("Close _Other Tabs", null, "", tabs.Count > 1, () => CloseTabs(header, 0)));
            menu.Items.Add(ThemedMenu.Entry("Close Tabs to the _Right", null, "", place < tabs.Count - 1, () => CloseTabs(header, 1)));
            menu.Items.Add(ThemedMenu.Entry("Close _All Tabs", Icons.CloseAll, "", true, () => CloseTabs(header, 2)));
            menu.Items.Add(ThemedMenu.Line());
            menu.Items.Add(ThemedMenu.Entry(header.IsPinned ? "Un_pin Tab" : "_Pin Tab", Icons.Pin, "", true, () => SetPinned(header, !header.IsPinned)));
            menu.Items.Add(ThemedMenu.Line());
            menu.Items.Add(ThemedMenu.Entry("Copy Full _Path", null, "", tab.SceneFile != null, () =>
            {
                try
                {
                    Clipboard.SetText(tab.SceneFile);
                }
                catch (Exception)
                {
                    // (the clipboard is in use by another program)
                }
            }));
            menu.Items.Add(ThemedMenu.Entry("Open in File _Explorer", Icons.OpenInExplorer, "", tab.SceneFile != null && File.Exists(tab.SceneFile), () =>
            {
                System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + tab.SceneFile + "\"");
            }));
            header.ContextMenu = menu;
        }

        // Tabs are closed: all but the one (0), those after it (1), or all (2)
        private void CloseTabs(RenderTabHeader from, int which)
        {
            RenderTabHeader[] all = tabs.ToArray();
            int place = tabs.IndexOf(from);
            for (int i = 0; i < all.Length; ++i)
            {
                bool close = which == 2 || (which == 0 && all[i] != from) || (which == 1 && i > place);
                if (close)
                {
                    OnTabClosed(all[i], EventArgs.Empty);
                }
            }
        }

        // A pinned tab moves to the end of the pinned ones at the left, and a tab that is unpinned to the start of the others
        private void SetPinned(RenderTabHeader header, bool pinned)
        {
            if (header.IsPinned == pinned)
            {
                return;
            }
            pinnedStrip.Children.Remove(header);
            tabStrip.Children.Remove(header);
            header.IsPinned = pinned;
            if (pinned)
            {
                pinnedStrip.Children.Add(header);
            }
            else
            {
                tabStrip.Children.Insert(0, header);
            }
            SortTabs();
            (pinned ? pinnedStrip : tabStrip).ScrollIntoView(header);
        }

        // MainWindow Private Members
        // The importance mask: a stroke of the brush goes to the mask of the scene that is shown, and what changed goes to the render (the file the
        // render reads) and to the red overlay, at most every 50 milliseconds
        private void OnMaskStroke(Point at, PaintPhase phase, double pressure, bool inverted)
        {
            PaintOptionsBar options = imageToolbar.Options;
            if (phase == PaintPhase.Begin)
            {
                // (the start of a stroke, whatever happens to it: no line is drawn from where the last one ended, or from where it never was; the end of
                // the pen that erases erases, and the stroke stays what it began as)
                strokeOpen = false;
                strokeErase = zoomPanel.ZoomMode == ZoomPanelMode.Erase || inverted;
            }
            if (current == null || !current.EnsureMask(noisePanel.Blend))
            {
                return;
            }
            if (phase != PaintPhase.End)
            {
                strokePressure = pressure;
            }
            Point target = at;
            if (strokeOpen && phase != PaintPhase.End && options.Smoothing > 0)
            {
                // (the stroke follows the pen a part of the way, and catches up when the pen is lifted)
                double follow = 1 - 0.95 * options.Smoothing;
                target = new Point(lastStroke.X + (at.X - lastStroke.X) * follow, lastStroke.Y + (at.Y - lastStroke.Y) * follow);
            }
            double radius = options.Radius * (options.PressureChangesSize ? Math.Max(0.05, strokePressure) : 1);
            double value = strokeErase ? 0 : options.Intensity * (options.PressureChangesIntensity ? strokePressure : 1);
            // (the first point that is painted of a stroke is a dab, and the line goes from there: a stroke that could not start, because the mask was not
            // there yet, starts at its first move)
            current.Mask.Stroke(strokeOpen ? lastStroke : target, target, !strokeOpen, radius, value, options.Hardness, options.Spacing, options.SquareTip);
            strokeOpen = phase != PaintPhase.End;
            lastStroke = target;
            if (phase == PaintPhase.End || DateTime.UtcNow - lastMaskFlush > TimeSpan.FromMilliseconds(50))
            {
                FlushMask();
            }
        }

        // The stroke that the brush window shows: the painter of the mask draws a wave with the settings (a large brush is shown smaller, and with
        // the pen pressure on, the stroke swells and thins as a pen would make it)
        private void ShowBrushPreview()
        {
            PaintOptionsBar options = imageToolbar.Options;
            int width = PaintOptionsBar.PreviewWidth, height = PaintOptionsBar.PreviewHeight;
            MaskPainter painter = new MaskPainter(width, height);
            double radius = Math.Min(options.Radius, 0.4 * height);
            Point previous = new Point(0, 0);
            const int steps = 80;
            for (int i = 0; i <= steps; ++i)
            {
                double t = (double)i / steps;
                Point at = new Point(14 + t * (width - 28), 0.5 * height + 0.2 * height * Math.Sin(2 * Math.PI * t));
                double pressure = options.PressureChangesSize || options.PressureChangesIntensity ? 0.3 + 0.7 * Math.Sin(Math.PI * t) : 1;
                double shown = radius * (options.PressureChangesSize ? Math.Max(0.05, pressure) : 1);
                double value = options.Intensity * (options.PressureChangesIntensity ? pressure : 1);
                painter.Stroke(i == 0 ? at : previous, at, i == 0, shown, value, options.Hardness, options.Spacing, options.SquareTip);
                previous = at;
            }
            byte[] grey = new byte[width * height];
            for (int i = 0; i < grey.Length; ++i)
            {
                grey[i] = (byte)(255 - painter.Pixels[i]);
            }
            options.SetPreview(grey);
        }

        private void OnMaskSelected(SelectionShape shape, Point[] points, SelectionCombine combine)
        {
            if (current == null || !current.EnsureMask(noisePanel.Blend))
            {
                return;
            }
            current.Mask.Select(shape, points, combine);
            ShowSelection();
        }

        // Whether the point of the panel is in the selection: CursorLeft and CursorTop of a menu are in the space of the element that was hit, so the pointer
        // is asked for the place in the panel, the same place that every selection tool takes its point from. A pixel of the selection within 4 pixels of the
        // screen counts, as the selection of the wand has holes where the film is noisy
        private bool InsideSelection(Point panelPoint)
        {
            if (current == null || current.Mask == null)
            {
                return false;
            }
            Point at = zoomPanel.PanelToImage(panelPoint);
            Point next = zoomPanel.PanelToImage(new Point(panelPoint.X + 1, panelPoint.Y));
            double imagePerScreen = Math.Max(1e-6, Math.Abs(next.X - at.X));
            int radius = (int)Math.Min(64, Math.Ceiling(4 * imagePerScreen));
            return current.Mask.Contains(at) || current.Mask.ContainsNear(at, radius);
        }

        // The paint bucket: inside the selection it fills the selection with the intensity of the brush, anywhere else (or with no selection) the whole film
        private void OnMaskBucket(Point at)
        {
            if (current == null || !current.EnsureMask(noisePanel.Blend))
            {
                return;
            }
            double value = imageToolbar.Options.Intensity;
            if (current.Mask.SelectionActive && InsideSelection(Mouse.GetPosition(zoomPanel)))
            {
                current.Mask.Fill(value);
            }
            else
            {
                current.Mask.FillAll(value);
            }
            FlushMask();
        }

        // The wand: the pixels of the film that are like the one clicked are selected (as the film shows them, with the tolerance and the contiguity of
        // the window of the tool)
        private void OnMaskWand(Point at, SelectionCombine combine)
        {
            if (current == null || bitmap == null || pixels == null || !current.EnsureMask(noisePanel.Blend))
            {
                return;
            }
            current.Mask.SelectSimilar(pixels, bitmap.PixelWidth, bitmap.PixelHeight, at, imageToolbar.Options.Tolerance, imageToolbar.Options.Contiguous, combine);
            ShowSelection();
        }

        // The selection is inverted, or taken away
        // The whole image is selected (what is not selected, inverted, once nothing is)
        private void SelectAll()
        {
            if (current == null || !current.NoiseAware)
            {
                return;
            }
            if (current == null || !current.EnsureMask(noisePanel.Blend))
            {
                return;
            }
            current.Mask.Deselect();
            current.Mask.Invert();
            ShowSelection();
        }

        private void ChangeSelection(bool invert)
        {
            if (current == null || !current.EnsureMask(noisePanel.Blend))
            {
                return;
            }
            if (invert)
            {
                current.Mask.Invert();
            }
            else
            {
                current.Mask.Deselect();
            }
            ShowSelection();
        }

        // The selection (or, with everything, the whole image) is set to a value
        private void FillMask(double value, bool everything)
        {
            if (current == null || !current.EnsureMask(noisePanel.Blend))
            {
                return;
            }
            if (everything)
            {
                current.Mask.Clear();
            }
            else
            {
                current.Mask.Fill(value);
            }
            FlushMask();
        }

        private void FlushMask()
        {
            lastMaskFlush = DateTime.UtcNow;
            if (current == null || current.Mask == null)
            {
                return;
            }
            int x, y, width, height;
            byte[] block;
            if (!current.Mask.TakeChanges(out x, out y, out width, out height, out block))
            {
                return;
            }
            current.WriteMask(block, x, y, width, height);
            EnsureOverlay();
            current.Mask.DrawOverlay(current.MaskOverlay, x, y, width, height, 1.0);
            imageToolbar.SetContext(current.Mask.SelectionActive, current.Mask.IsPainted);
        }

        private void EnsureOverlay()
        {
            if (current.MaskOverlay == null)
            {
                current.MaskOverlay = new WriteableBitmap(current.Mask.Width, current.Mask.Height, 96, 96, PixelFormats.Pbgra32, null);
                current.Mask.DrawOverlay(current.MaskOverlay, 0, 0, current.Mask.Width, current.Mask.Height, 1.0);
            }
            ShowMaskOverlay();
        }

        // The overlay and the selection of the scene that is shown (none for a scene without a mask)
        private void ShowMaskOverlay()
        {
            maskImage.Source = current == null ? null : current.MaskOverlay;
            maskImage.Opacity = noisePanel.ShowsOverlay ? 0.6 : 0;
            ShowSelection();
        }

        // The marching ants of the selection of the scene that is shown, and the buttons for what can be done with it
        private void ShowSelection()
        {
            bool has = current != null && current.Mask != null;
            zoomPanel.SetSelectionOutline(has && current.Mask.SelectionActive ? current.Mask.Outline() : null);
            imageToolbar.SetContext(has && current.Mask.SelectionActive, has && current.Mask.IsPainted);
        }

        private bool strokeOpen, strokeErase;
        private double strokePressure = 1;
        private NoiseAwarePanel noisePanel;
        private RenderTab targetShownFor;
        private Point lastStroke;
        private DateTime lastMaskFlush = DateTime.MinValue;
        private ImageToolbar imageToolbar;
        private ZoomBar zoomBar;
        private readonly List<RenderTabHeader> tabs = new List<RenderTabHeader>();
        private RenderTab current;
        private DateTime lastMemoryLine = DateTime.MinValue;
        private WriteableBitmap bitmap;
        private byte[] pixels;
        private const int ThumbnailWidth = 96;
        private LayersPanel layersPanel;
        private LightGroupsPanel lightPanel;
        private ExposurePanel exposurePanel;
        private bool exposurePlaced;
        private Navigator navigator;
        private DockPanelItem layersItem, lightItem, exposureItem, navigatorItem, histogramItem, brushItem, noiseItem, oidnItem, pipelineItem;
        private bool brushPlaced, noisePlaced, oidnPlaced, pipelinePlaced;
        private OidnPanel oidnPanel;
        private bool denoising;
        private PipelinePanel pipelinePanel;
        private bool pipelineRunning, pipelineRunAgain;
        private HistogramPanel histogram;
        private bool histogramPlaced;
        private readonly DispatcherTimer statusTimer;
    }
}
