// (not in pbrt-v4) magiview3/PipelinePanel.cs
//
// The Pipeline panel: the image pipeline of the viewer, a stack of effects that is run on a layer of the render and makes layers of its own. The
// effects are those of src/pbrt/imagepipeline: SuperLuxCore's plugins (tone maps, gamma, bloom, vignetting, aberration, mist, camera response and
// so on), LuxRender's tone maps, the view transforms and film response looks of Blender, and the tools of pbrt's imgtool. Each effect of the stack
// can be turned off, moved and taken away, and its parameters are under the list. Like the Denoise panel it holds the settings and shows the
// progress, and the window does the work (OnPipelineRequested). It is made of the parts of the other windows, so it follows the scheme of the program.

using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using controls;
using ImageEffect = pbrt.ImageEffect;
using EffectValues = pbrt.EffectValues;
using EffectStep = pbrt.EffectStep;
using EffectRegistry = pbrt.EffectRegistry;

namespace magiview3
{
    // PipelinePanel Definition
    public sealed class PipelinePanel : ScrollViewer
    {
        // The icon of the panel: a warp pipe, the wide rim over the tube with a line of light along it (a stroked drawing on a grid of 24, as the icons of the other windows)
        public const string Icon = "M4.5,3.5 H19.5 V8.5 H4.5 Z M6.5,8.5 V20.5 H17.5 V8.5 M9.5,11.5 V17.5";

        // PipelinePanel Public Methods
        public PipelinePanel()
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Hidden;
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            Background = Brushes.Transparent;
            StackPanel panel = new StackPanel();
            Content = panel;
            TextBlock title;
            panel.Children.Add(PanelKit.Header("Pipeline", out title, MakeMenu));

            // The layer that the stack is run on, and how the result is shown
            StackPanel inputBox = new StackPanel();
            inputBox.Children.Add(Heading("Input"));
            TextBlock channelCaption = PanelKit.Caption("Channel");
            channelCaption.Margin = new Thickness(0, 0, 0, 2);
            inputBox.Children.Add(channelCaption);
            channel = new ChoiceBox();
            channel.HorizontalAlignment = HorizontalAlignment.Stretch;
            channel.Items.Add("Colour");
            channel.SelectedIndex = 0;
            channel.ToolTip = "The layer of the Layers panel that the effects are run on (a colour layer: three channels)";
            inputBox.Children.Add(channel);
            TextBlock outputCaption = PanelKit.Caption("Result");
            outputCaption.Margin = new Thickness(0, 8, 0, 2);
            inputBox.Children.Add(outputCaption);
            output = new ChoiceBox();
            output.Items.Add("Linear light (the view adds sRGB)");
            output.Items.Add("Already encoded (shown as it is)");
            output.SelectedIndex = 0;
            output.HorizontalAlignment = HorizontalAlignment.Stretch;
            output.ToolTip = "Linear: the tone maps and the views of Blender, which make light that the screen encodes. Already encoded: a stack that ends with the gamma correction (or the gamma of imgtool)";
            inputBox.Children.Add(output);
            layerPerEffect = PanelKit.Check("A layer for each effect", false);
            layerPerEffect.ToolTip = "Every effect of the stack that is on makes a layer, as it is after that effect; if not, only the end of the stack does";
            inputBox.Children.Add(layerPerEffect);
            autoUpdate = PanelKit.Check("Run again when the image changes", false);
            autoUpdate.ToolTip = "The stack is run again for each new image of the render and each change of an effect (the long effects make it slow)";
            inputBox.Children.Add(autoUpdate);
            panel.Children.Add(Section(inputBox));

            // The stack
            StackPanel stackBox = new StackPanel();
            stackBox.Children.Add(Heading("Effects"));
            listHost = new StackPanel();
            stackBox.Children.Add(listHost);
            StackPanel addRow = new StackPanel();
            addRow.Margin = new Thickness(0, 8, 0, 0);
            TextBlock addCaption = PanelKit.Caption("Add an effect");
            addCaption.Margin = new Thickness(0, 0, 0, 2);
            addRow.Children.Add(addCaption);
            sources = new ChoiceBox();
            sources.HorizontalAlignment = HorizontalAlignment.Stretch;
            foreach (string source in SourceNames())
            {
                sources.Items.Add(source);
            }
            sources.SelectionChanged += (object sender, SelectionChangedEventArgs e) => FillEffects();
            addRow.Children.Add(sources);
            effects = new ChoiceBox();
            effects.HorizontalAlignment = HorizontalAlignment.Stretch;
            effects.Margin = new Thickness(0, 4, 0, 0);
            addRow.Children.Add(effects);
            ThemedButton addButton = new ThemedButton("", "Add", ThemedButtonStyle.Standard, 24);
            addButton.HorizontalAlignment = HorizontalAlignment.Left;
            addButton.Padding = new Thickness(14, 0, 14, 0);
            addButton.Margin = new Thickness(0, 6, 0, 0);
            addButton.ToolTip = "Put the effect at the end of the stack";
            addButton.Click += (object sender, EventArgs e) => AddSelectedEffect();
            addRow.Children.Add(addButton);
            stackBox.Children.Add(addRow);
            panel.Children.Add(Section(stackBox));

            // The parameters of the effect that is selected
            parameterBox = new StackPanel();
            panel.Children.Add(Section(parameterBox));

            // The button, the progress and the words of what is there
            StackPanel actionBox = new StackPanel();
            runButton = new ThemedButton("", "Run", ThemedButtonStyle.Standard, 28);
            runButton.HorizontalAlignment = HorizontalAlignment.Left;
            runButton.Padding = new Thickness(14, 0, 14, 0);
            runButton.ToolTip = "Run the stack on the image as it is now";
            runButton.Click += (object sender, EventArgs e) => RaiseRun();
            actionBox.Children.Add(runButton);
            progress = new ProgressBar();
            progress.Height = 6;
            progress.Margin = new Thickness(0, 8, 0, 0);
            progress.IsIndeterminate = true;
            progress.Visibility = Visibility.Collapsed;
            actionBox.Children.Add(progress);
            status = PanelKit.Caption("");
            actionBox.Children.Add(status);
            Border last = Section(actionBox);
            last.BorderThickness = new Thickness(0);
            panel.Children.Add(last);

            sources.SelectedIndex = 0;
            AddPreset(Presets[0]);
        }

        // Raised by the button (and by a change, where the panel is set to run again): the window takes the image and runs the stack
        public event EventHandler RunRequested;

        // Raised by the menu: the layers of the pipeline are taken away
        public event EventHandler DiscardRequested;

        // Asked when the menu opens: whether there is an image to run on, and whether there are layers to take away
        public Func<bool> CanRun;
        public Func<bool> CanDiscard;

        // The effects of the stack, in order (the window runs a copy of them)
        public List<EffectStep> Steps
        {
            get { return steps; }
        }

        // The name of the layer that the stack is run on ("" : the colour of the image)
        public string InputName
        {
            get { return channel.SelectedIndex > 0 && channel.SelectedIndex - 1 < inputNames.Count ? inputNames[channel.SelectedIndex - 1] : ""; }
        }

        public bool LayerPerEffect
        {
            get { return layerPerEffect.IsChecked == true; }
        }

        public bool AutoUpdate
        {
            get { return autoUpdate.IsChecked == true; }
        }

        // Whether the result is already encoded for the screen (the layers are then shown as they are, not with the sRGB curve)
        public bool ResultIsEncoded
        {
            get { return output.SelectedIndex == 1; }
        }

        // The layers that the stack can be run on: the colour of the image and any other layer of three channels (set by the window for each image)
        public void SetInputs(List<string> names, List<string> titles)
        {
            string chosen = InputName;
            if (channel.Items.Count == titles.Count + 1 && inputNames.Count == names.Count)
            {
                bool same = true;
                for (int i = 0; i < names.Count; ++i)
                {
                    same = same && names[i] == inputNames[i] && (string)channel.Items[i + 1] == titles[i];
                }
                if (same)
                {
                    return;
                }
            }
            inputNames = names;
            channel.Items.Clear();
            channel.Items.Add("Colour");
            foreach (string name in titles)
            {
                channel.Items.Add(name);
            }
            int index = chosen == "" ? -1 : names.IndexOf(chosen);
            channel.SelectedIndex = index < 0 ? 0 : index + 1;
        }

        // Whether a run is under way (the button is off for it)
        public void SetBusy(bool busy)
        {
            runButton.IsEnabled = !busy;
            progress.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        }

        public void SetStatus(string text)
        {
            status.Text = text;
        }

        // The button is off where there is no image to run on
        public void SetAvailable(bool available)
        {
            runButton.IsEnabled = available;
        }

        // PipelinePanel Private Methods
        private ContextMenu MakeMenu()
        {
            ContextMenu menu = ThemedMenu.Create();
            bool canRun = CanRun == null || CanRun();
            bool canDiscard = CanDiscard != null && CanDiscard();
            menu.Items.Add(ThemedMenu.Entry("_Run", Icons.Play, "", canRun, RaiseRun));
            menu.Items.Add(ThemedMenu.Entry("_Remove the pipeline layers", Icons.ClearMask, "", canDiscard, () =>
            {
                if (DiscardRequested != null)
                {
                    DiscardRequested(this, EventArgs.Empty);
                }
            }));
            menu.Items.Add(ThemedMenu.Line());
            foreach (PipelinePreset preset in Presets)
            {
                PipelinePreset chosen = preset;
                menu.Items.Add(ThemedMenu.Entry(preset.Name, null, "", true, () => AddPreset(chosen)));
            }
            menu.Items.Add(ThemedMenu.Line());
            menu.Items.Add(ThemedMenu.Entry("_Clear the stack", Icons.Reset, "", steps.Count > 0, () =>
            {
                steps.Clear();
                selected = null;
                Rebuild();
                RaiseChanged();
            }));
            return menu;
        }

        private void RaiseRun()
        {
            if (RunRequested != null)
            {
                RunRequested(this, EventArgs.Empty);
            }
        }

        // A change of the stack or of a parameter: the stack is run again where the panel is set to
        private void RaiseChanged()
        {
            if (autoUpdate.IsChecked == true)
            {
                RaiseRun();
            }
        }

        private static List<string> SourceNames()
        {
            List<string> names = new List<string>();
            foreach (ImageEffect effect in EffectRegistry.All)
            {
                if (!names.Contains(effect.Source))
                {
                    names.Add(effect.Source);
                }
            }
            return names;
        }

        private void FillEffects()
        {
            effects.Items.Clear();
            string source = sources.SelectedItem as string;
            foreach (ImageEffect effect in EffectRegistry.All)
            {
                if (effect.Source == source)
                {
                    effects.Items.Add(effect.Name);
                }
            }
            effects.SelectedIndex = effects.Items.Count > 0 ? 0 : -1;
        }

        private void AddSelectedEffect()
        {
            string source = sources.SelectedItem as string;
            string name = effects.SelectedItem as string;
            ImageEffect effect = source == null || name == null ? null : EffectRegistry.Find(source, name);
            if (effect == null)
            {
                return;
            }
            Add(effect, effect.DefaultValues());
        }

        private void Add(ImageEffect effect, EffectValues values)
        {
            EffectStep step = new EffectStep();
            step.Effect = effect;
            step.Values = values;
            steps.Add(step);
            selected = step;
            Rebuild();
            RaiseChanged();
        }

        // The stack of a preset replaces the one there is
        private void AddPreset(PipelinePreset preset)
        {
            steps.Clear();
            foreach (PipelinePresetStep entry in preset.Steps)
            {
                ImageEffect effect = EffectRegistry.Find(entry.Source, entry.Name);
                if (effect == null)
                {
                    continue;
                }
                EffectValues values = effect.DefaultValues();
                if (entry.Parameter != null)
                {
                    values[entry.Parameter] = entry.Value;
                }
                EffectStep step = new EffectStep();
                step.Effect = effect;
                step.Values = values;
                steps.Add(step);
            }
            output.SelectedIndex = preset.Encoded ? 1 : 0;
            selected = steps.Count > 0 ? steps[0] : null;
            Rebuild();
            RaiseChanged();
        }

        // The list of the stack and the parameters of the effect that is selected
        private void Rebuild()
        {
            listHost.Children.Clear();
            if (steps.Count == 0)
            {
                listHost.Children.Add(PanelKit.Caption("The stack is empty: add an effect, or take a stack from the menu of the window."));
            }
            for (int i = 0; i < steps.Count; ++i)
            {
                listHost.Children.Add(MakeRow(i));
            }
            parameterBox.Children.Clear();
            if (selected != null)
            {
                parameterBox.Children.Add(Heading(selected.Effect.Source + ": " + selected.Effect.Name));
                parameterBox.Children.Add(EffectParameterEditor.Build(selected.Effect, selected.Values, RaiseChanged));
                parameterBox.Visibility = Visibility.Visible;
            }
            else
            {
                parameterBox.Visibility = Visibility.Collapsed;
            }
        }

        // A row of the list: the check box that turns the effect on, its name, and the buttons that move it and take it away
        private UIElement MakeRow(int index)
        {
            EffectStep step = steps[index];
            Border row = new Border();
            row.CornerRadius = new CornerRadius(4);
            row.Padding = new Thickness(4, 2, 2, 2);
            row.Margin = new Thickness(0, 1, 0, 1);
            row.Background = step == selected ? DockTheme.Checked : Brushes.Transparent;
            Grid grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            CheckBox enabled = ThemedSlider.Check(new CheckBox());
            enabled.IsChecked = step.Enabled;
            enabled.VerticalAlignment = VerticalAlignment.Center;
            enabled.ToolTip = "The effect is run when this is on";
            enabled.Checked += (object sender, RoutedEventArgs e) =>
            {
                step.Enabled = true;
                RaiseChanged();
            };
            enabled.Unchecked += (object sender, RoutedEventArgs e) =>
            {
                step.Enabled = false;
                RaiseChanged();
            };
            grid.Children.Add(enabled);
            StackPanel names = new StackPanel();
            names.Margin = new Thickness(8, 0, 4, 0);
            names.VerticalAlignment = VerticalAlignment.Center;
            TextBlock name = new TextBlock();
            name.Text = step.Effect.Name;
            name.Foreground = DockTheme.Text;
            name.TextTrimming = TextTrimming.CharacterEllipsis;
            TextBlock source = new TextBlock();
            source.Text = step.Effect.Source;
            source.FontSize = 11;
            source.Foreground = DockTheme.TextDim;
            names.Children.Add(name);
            names.Children.Add(source);
            Grid.SetColumn(names, 1);
            grid.Children.Add(names);
            IconButton up = new IconButton(Icons.Chevron, "Move up", 22);
            up.Turn(180);
            up.Click += (object sender, EventArgs e) => Move(index, -1);
            Grid.SetColumn(up, 2);
            grid.Children.Add(up);
            IconButton down = new IconButton(Icons.Chevron, "Move down", 22);
            down.Click += (object sender, EventArgs e) => Move(index, 1);
            Grid.SetColumn(down, 3);
            grid.Children.Add(down);
            IconButton remove = new IconButton(Icons.Close, "Take away", 22);
            remove.Click += (object sender, EventArgs e) =>
            {
                steps.RemoveAt(index);
                if (selected == step)
                {
                    selected = steps.Count > 0 ? steps[Math.Min(index, steps.Count - 1)] : null;
                }
                Rebuild();
                RaiseChanged();
            };
            Grid.SetColumn(remove, 4);
            grid.Children.Add(remove);
            row.Child = grid;
            // (a press on the name shows the parameters of the effect; the buttons and the check box keep their own presses)
            names.Background = Brushes.Transparent;
            names.MouseLeftButtonUp += (object sender, MouseButtonEventArgs e) =>
            {
                selected = step;
                Rebuild();
            };
            row.MouseEnter += (object sender, MouseEventArgs e) =>
            {
                if (step != selected)
                {
                    row.Background = DockTheme.ButtonHover;
                }
            };
            row.MouseLeave += (object sender, MouseEventArgs e) => row.Background = step == selected ? DockTheme.Checked : Brushes.Transparent;
            return row;
        }

        private void Move(int index, int direction)
        {
            int target = index + direction;
            if (target < 0 || target >= steps.Count)
            {
                return;
            }
            EffectStep moved = steps[index];
            steps.RemoveAt(index);
            steps.Insert(target, moved);
            Rebuild();
            RaiseChanged();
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

        // PipelinePanel Private Types
        private sealed class PipelinePresetStep
        {
            public PipelinePresetStep(string source, string name, string parameter, double value)
            {
                Source = source;
                Name = name;
                Parameter = parameter;
                Value = value;
            }

            public string Source;
            public string Name;
            public string Parameter;
            public double Value;
        }

        private sealed class PipelinePreset
        {
            public PipelinePreset(string name, bool encoded, params PipelinePresetStep[] steps)
            {
                Name = name;
                Encoded = encoded;
                Steps = steps;
            }

            public string Name;
            public bool Encoded;
            public PipelinePresetStep[] Steps;
        }

        // PipelinePanel Private Members
        private static readonly PipelinePreset[] Presets = new PipelinePreset[]
        {
            new PipelinePreset("Stack: SuperLuxCore (auto linear, gamma)", true,
                new PipelinePresetStep("SuperLuxCore", "TONEMAP_AUTOLINEAR", null, 0),
                new PipelinePresetStep("SuperLuxCore", "GAMMA_CORRECTION", null, 0)),
            new PipelinePreset("Stack: SuperLuxCore (bloom, Reinhard, vignetting, gamma)", true,
                new PipelinePresetStep("SuperLuxCore", "BLOOM", null, 0),
                new PipelinePresetStep("SuperLuxCore", "TONEMAP_REINHARD02", null, 0),
                new PipelinePresetStep("SuperLuxCore", "VIGNETTING", null, 0),
                new PipelinePresetStep("SuperLuxCore", "GAMMA_CORRECTION", null, 0)),
            new PipelinePreset("Stack: LuxRender (Reinhard)", false,
                new PipelinePresetStep("LuxRender", "reinhard", null, 0)),
            new PipelinePreset("Stack: Blender Filmic", false,
                new PipelinePresetStep("Blender", "view transform", "view", 1)),
            new PipelinePreset("Stack: Blender AgX", false,
                new PipelinePresetStep("Blender", "view transform", "view", 2)),
        };

        private readonly List<EffectStep> steps = new List<EffectStep>();
        private EffectStep selected;
        private List<string> inputNames = new List<string>();
        private readonly ChoiceBox channel, output, sources, effects;
        private readonly CheckBox layerPerEffect, autoUpdate;
        private readonly StackPanel listHost, parameterBox;
        private readonly ThemedButton runButton;
        private readonly ProgressBar progress;
        private readonly TextBlock status;
    }

    // PipelineLayer Definition: an image that the pipeline made (after the whole stack, or after one effect), as the Layers panel lists it
    public sealed class PipelineLayer
    {
        public PipelineLayer(string name, string title, float[] rgb, int width, int height, bool encoded)
        {
            Name = name;
            Title = title;
            Rgb = rgb;
            Width = width;
            Height = height;
            Encoded = encoded;
        }

        public string Name { get; private set; }
        public string Title { get; private set; }
        public float[] Rgb { get; private set; }
        public int Width { get; private set; }
        public int Height { get; private set; }
        public bool Encoded { get; private set; }

        // The group of the layer: light that the screen encodes (shown with the sRGB curve), or values that are already encoded (shown as they are)
        public ChannelGroup Group()
        {
            string[] channels = new string[] { Name + ".R", Name + ".G", Name + ".B" };
            ChannelGroup group = new ChannelGroup(Name, Title, channels, new string[] { "R", "G", "B" }, Encoded ? ChannelDisplay.Unit : ChannelDisplay.Colour01, false, false);
            group.ExternalData = Rgb;
            group.ExternalWidth = Width;
            group.ExternalHeight = Height;
            return group;
        }
    }
}
