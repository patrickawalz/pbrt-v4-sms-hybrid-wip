// (not in pbrt-v4) magiview3/EffectParameterEditor.cs
//
// The controls of the parameters of an image effect (the effects of src/pbrt/imagepipeline), made from the parameter list of the effect: a thin blue
// slider under its name for a number of a small range, a stepper for one of a large range, a check box, a drop box for a choice, and a field for a
// name or a file. The Pipeline panel shows them for the effect that is selected, and the Exposure panel for its view transform. They are made of the
// parts of the other windows (PanelKit, ThemedSlider, ChoiceBox, ThemedStepper) and the brushes of DockTheme, so they follow the scheme of the program.

using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using controls;
using ImageEffect = pbrt.ImageEffect;
using EffectValues = pbrt.EffectValues;
using EffectParameter = pbrt.EffectParameter;
using EffectParameterKind = pbrt.EffectParameterKind;

namespace magiview3
{
    // EffectParameterEditor Definition
    public static class EffectParameterEditor
    {
        // EffectParameterEditor Public Methods

        // The controls of every parameter of the effect, that change `values` and call `changed` after each change
        public static StackPanel Build(ImageEffect effect, EffectValues values, Action changed)
        {
            StackPanel panel = new StackPanel();
            foreach (EffectParameter parameter in effect.Parameters)
            {
                if (parameter.Kind == EffectParameterKind.Boolean)
                {
                    panel.Children.Add(BooleanRow(parameter, values, changed));
                }
                else if (parameter.Kind == EffectParameterKind.Choice)
                {
                    panel.Children.Add(ChoiceRow(parameter, values, changed));
                }
                else if (parameter.Kind == EffectParameterKind.Text)
                {
                    panel.Children.Add(TextRow(parameter, values, changed));
                }
                else if (parameter.Maximum - parameter.Minimum <= SliderRangeLimit)
                {
                    panel.Children.Add(SliderRow(parameter, values, changed));
                }
                else
                {
                    panel.Children.Add(StepperRow(parameter, values, changed));
                }
            }
            if (panel.Children.Count == 0)
            {
                panel.Children.Add(PanelKit.Caption("This effect has no parameters."));
            }
            return panel;
        }

        // EffectParameterEditor Private Methods
        private static UIElement BooleanRow(EffectParameter parameter, EffectValues values, Action changed)
        {
            CheckBox box = PanelKit.Check(parameter.Name, values.Boolean(parameter.Name));
            box.Checked += (object sender, RoutedEventArgs e) =>
            {
                values[parameter.Name] = 1;
                changed();
            };
            box.Unchecked += (object sender, RoutedEventArgs e) =>
            {
                values[parameter.Name] = 0;
                changed();
            };
            return box;
        }

        private static UIElement ChoiceRow(EffectParameter parameter, EffectValues values, Action changed)
        {
            StackPanel row = new StackPanel();
            row.Margin = new Thickness(0, 4, 0, 0);
            row.Children.Add(Name(parameter.Name));
            ChoiceBox box = new ChoiceBox();
            string[] choices = parameter.Choices ?? new string[0];
            foreach (string choice in choices)
            {
                box.Items.Add(choice);
            }
            box.HorizontalAlignment = HorizontalAlignment.Stretch;
            int index = values.Integer(parameter.Name);
            box.SelectedIndex = Math.Max(0, Math.Min(choices.Length - 1, index));
            box.SelectionChanged += (object sender, SelectionChangedEventArgs e) =>
            {
                if (box.SelectedIndex >= 0)
                {
                    values[parameter.Name] = box.SelectedIndex;
                    changed();
                }
            };
            row.Children.Add(box);
            return row;
        }

        private static UIElement SliderRow(EffectParameter parameter, EffectValues values, Action changed)
        {
            StackPanel row = new StackPanel();
            row.Margin = new Thickness(0, 4, 0, 0);
            TextBlock number;
            row.Children.Add(PanelKit.Label(parameter.Name, out number));
            bool whole = parameter.Kind == EffectParameterKind.Integer;
            Slider slider = ThemedSlider.Create(parameter.Minimum, parameter.Maximum, values[parameter.Name]);
            if (whole)
            {
                slider.IsSnapToTickEnabled = true;
                slider.TickFrequency = 1;
            }
            number.Text = Format(slider.Value, whole);
            slider.ValueChanged += (object sender, RoutedPropertyChangedEventArgs<double> e) =>
            {
                values[parameter.Name] = slider.Value;
                number.Text = Format(slider.Value, whole);
                changed();
            };
            row.Children.Add(slider);
            return row;
        }

        private static UIElement StepperRow(EffectParameter parameter, EffectValues values, Action changed)
        {
            StackPanel row = new StackPanel();
            row.Margin = new Thickness(0, 4, 0, 0);
            row.Children.Add(Name(parameter.Name));
            bool whole = parameter.Kind == EffectParameterKind.Integer;
            double magnitude = Math.Max(Math.Abs(parameter.Default), 0.01);
            double step = whole ? 1 : Math.Pow(10, Math.Floor(Math.Log10(magnitude)) - 1);
            ThemedStepper stepper = new ThemedStepper(parameter.Minimum, parameter.Maximum, values[parameter.Name], step, "", "0.###", whole);
            stepper.HorizontalAlignment = HorizontalAlignment.Left;
            stepper.ValueChanged += (object sender, EventArgs e) =>
            {
                values[parameter.Name] = stepper.Value;
                changed();
            };
            row.Children.Add(stepper);
            return row;
        }

        // A name or a file: a field of the look of the other fields, and where the effect has names to choose from, a drop box of them that fills the field
        private static UIElement TextRow(EffectParameter parameter, EffectValues values, Action changed)
        {
            StackPanel row = new StackPanel();
            row.Margin = new Thickness(0, 4, 0, 0);
            row.Children.Add(Name(parameter.Name));
            TextBox field = new TextBox();
            Border frame = new Border();
            frame.Background = DockTheme.FieldFill;
            frame.BorderBrush = DockTheme.FieldEdge;
            frame.BorderThickness = new Thickness(1);
            frame.CornerRadius = new CornerRadius(4);
            frame.Height = 26;
            field.Background = Brushes.Transparent;
            field.BorderThickness = new Thickness(0);
            field.Foreground = DockTheme.Text;
            field.CaretBrush = DockTheme.Text;
            field.SelectionBrush = DockTheme.Accent;
            field.VerticalContentAlignment = VerticalAlignment.Center;
            field.Padding = new Thickness(6, 0, 6, 0);
            field.Text = values.Text(parameter.Name);
            field.ToolTip = parameter.Choices != null ? "A name from the list, or the path of a file" : "";
            frame.Child = field;
            bool setting = false;
            ChoiceBox box = null;
            if (parameter.Choices != null && parameter.Choices.Length > 0)
            {
                box = new ChoiceBox();
                foreach (string choice in parameter.Choices)
                {
                    box.Items.Add(choice);
                }
                box.HorizontalAlignment = HorizontalAlignment.Stretch;
                box.SelectedIndex = Array.IndexOf(parameter.Choices, field.Text);
                box.SelectionChanged += (object sender, SelectionChangedEventArgs e) =>
                {
                    if (box.SelectedIndex >= 0 && !setting)
                    {
                        setting = true;
                        field.Text = parameter.Choices[box.SelectedIndex];
                        setting = false;
                        values.SetText(parameter.Name, field.Text);
                        changed();
                    }
                };
                row.Children.Add(box);
                frame.Margin = new Thickness(0, 4, 0, 0);
            }
            field.TextChanged += (object sender, TextChangedEventArgs e) =>
            {
                if (setting)
                {
                    return;
                }
                values.SetText(parameter.Name, field.Text);
                if (box != null)
                {
                    setting = true;
                    box.SelectedIndex = Array.IndexOf(parameter.Choices, field.Text);
                    setting = false;
                }
                changed();
            };
            row.Children.Add(frame);
            return row;
        }

        private static TextBlock Name(string text)
        {
            TextBlock name = new TextBlock();
            name.Text = text;
            name.Foreground = DockTheme.TextDim;
            name.Margin = new Thickness(0, 0, 0, 2);
            return name;
        }

        private static string Format(double value, bool whole)
        {
            return whole ? Math.Round(value).ToString(CultureInfo.InvariantCulture) : value.ToString("G4", CultureInfo.InvariantCulture);
        }

        // EffectParameterEditor Private Members
        // (a number that has a range up to this much is a slider: the ranges of 0 to a million of some scales are steppers)
        private const double SliderRangeLimit = 1000;
    }
}
