// (not in pbrt-v4) ActivityBar.cs
//
// The activity bar of Visual Studio Code: a narrow column of icons at the side of the window, one for each panel of the dock; a button that
// is lit (with a bar at its edge) is the panel that is open, and a press asks for the panel to be opened or closed.

using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace controls
{
    // ActivityBar Definition
    public sealed class ActivityBar : Border
    {
        // ActivityBar Public Methods
        public ActivityBar()
        {
            Width = 44;
            // (on whole device pixels: at a scale of the screen that is not a whole number, the edge of the bar falls between two pixels and a line of the backdrop
            // shows between it and the panel beside it)
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            Background = DockTheme.ActivityBar;
            column = new StackPanel();
            column.Orientation = Orientation.Vertical;
            Child = column;
        }

        // A button for the panel of the name id, drawn by a path of a grid of 24 by 24 (a stroke, as the icons of the toolbar are)
        public void AddButton(string id, string toolTip, string pathData)
        {
            Entry entry = new Entry();
            entry.Id = id;
            entry.Tip = toolTip;
            Grid cell = new Grid();
            cell.Height = 44;
            cell.Background = Brushes.Transparent;
            cell.Cursor = Cursors.Hand;
            cell.ToolTip = Tip(toolTip);
            ToolTipService.SetPlacement(cell, System.Windows.Controls.Primitives.PlacementMode.Right);
            entry.Marker = new Border();
            entry.Marker.Width = 3;
            entry.Marker.HorizontalAlignment = HorizontalAlignment.Left;
            entry.Marker.Background = DockTheme.Accent;
            entry.Marker.Visibility = Visibility.Collapsed;
            Canvas canvas = new Canvas();
            canvas.Width = 24;
            canvas.Height = 24;
            // (an icon of the program is parts of a path divided by |, a part with a colour of its own starting "#rrggbb:"; here all are
            // of the colour of the bar)
            foreach (string part in pathData.Split('|'))
            {
                string data = part.StartsWith("#") && part.IndexOf(':') > 0 ? part.Substring(part.IndexOf(':') + 1) : part;
                Path path = new Path();
                path.Data = Geometry.Parse(data);
                path.StrokeThickness = 1.6;
                path.StrokeStartLineCap = PenLineCap.Round;
                path.StrokeEndLineCap = PenLineCap.Round;
                path.StrokeLineJoin = PenLineJoin.Round;
                canvas.Children.Add(path);
                entry.Icons.Add(path);
            }
            Viewbox box = new Viewbox();
            box.Width = 24;
            box.Height = 24;
            box.HorizontalAlignment = HorizontalAlignment.Center;
            box.VerticalAlignment = VerticalAlignment.Center;
            box.Child = canvas;
            cell.Children.Add(box);
            cell.Children.Add(entry.Marker);
            entry.Cell = cell;
            cell.MouseEnter += (object sender, MouseEventArgs e) => { entry.Hover = true; Paint(entry); };
            cell.MouseLeave += (object sender, MouseEventArgs e) => { entry.Hover = false; Paint(entry); };
            // (on the press, not the release: the tip that is showing closes on the press, and the window is not left waiting for the release)
            cell.MouseLeftButtonDown += (object sender, MouseButtonEventArgs e) =>
            {
                e.Handled = true;
                ToolTip shown = cell.ToolTip as ToolTip;
                if (shown != null)
                {
                    shown.IsOpen = false;
                }
                if (entry.Enabled && Pressed != null)
                {
                    Pressed(this, new ActivityPressedEventArgs(id));
                }
            };
            entries.Add(entry);
            column.Children.Add(cell);
            Paint(entry);
        }

        // The button of the panel is lit while the panel is open
        public void SetOpen(string id, bool open)
        {
            foreach (Entry entry in entries)
            {
                if (entry.Id == id)
                {
                    entry.Open = open;
                    Paint(entry);
                }
            }
        }

        // A button of a panel that cannot be used now (the render has no light groups, say) is dimmed, has no hover and does not answer a press; its
        // tip says why
        public void SetEnabled(string id, bool enabled, string toolTip)
        {
            foreach (Entry entry in entries)
            {
                if (entry.Id == id)
                {
                    // (the window asks on every update of the image: nothing is touched while nothing has changed, as a tip that is replaced under the cursor
                    // takes the click that is on its way)
                    if (entry.Enabled == enabled && entry.Tip == toolTip)
                    {
                        return;
                    }
                    entry.Enabled = enabled;
                    entry.Tip = toolTip;
                    entry.Cell.ToolTip = Tip(toolTip);
                    entry.Cell.Cursor = enabled ? Cursors.Hand : Cursors.Arrow;
                    Paint(entry);
                }
            }
        }

        public event EventHandler<ActivityPressedEventArgs> Pressed;

        // ActivityBar Private Methods

        // The tip of a button, at the edge of the bar: the window of a tip has room round it for its shadow, and with the offset of the tips of the film it would lie
        // over the right of the button and take the clicks there
        private static ToolTip Tip(string text)
        {
            ToolTip tip = ThemedToolTip.Create(text, "", "");
            tip.HorizontalOffset = 0;
            return tip;
        }

        private static void Paint(Entry entry)
        {
            Brush ink = entry.Open || entry.Hover ? DockTheme.ActivityIconActive : DockTheme.ActivityIcon;
            foreach (Path path in entry.Icons)
            {
                path.Stroke = ink;
                path.Opacity = entry.Enabled ? 1.0 : 0.35;
            }
            entry.Cell.Background = entry.Hover && entry.Enabled ? DockTheme.ActivityHover : Brushes.Transparent;
            entry.Marker.Visibility = entry.Open ? Visibility.Visible : Visibility.Collapsed;
        }

        // ActivityBar Private Types
        private sealed class Entry
        {
            public string Id;
            public Grid Cell;
            public readonly List<Path> Icons = new List<Path>();
            public Border Marker;
            public bool Open;
            public bool Hover;
            public bool Enabled = true;
            public string Tip;
        }

        // ActivityBar Private Members
        private readonly StackPanel column;
        private readonly List<Entry> entries = new List<Entry>();
    }

    // ActivityPressedEventArgs Definition
    public sealed class ActivityPressedEventArgs : EventArgs
    {
        public ActivityPressedEventArgs(string id)
        {
            Id = id;
        }

        public string Id { get; private set; }
    }
}
