// (not in pbrt-v4) TransparencyCheckerboard.cs
//
// The grey and white check that is behind a picture where it is transparent (the one of Photoshop: squares of 8 pixels of the screen, white and
// light grey, which stay that size when the picture is zoomed). The control is put behind the image of the film, in the same cell of the grid; the
// image has to be Pbgra32, and the check shows through wherever alpha is below 1. It can be turned off, then the cell is the colour of the background of the viewer.

using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace controls
{
    // TransparencyCheckerboard Definition
    public sealed class TransparencyCheckerboard : Border
    {
        // TransparencyCheckerboard Public Methods
        public TransparencyCheckerboard()
        {
            IsHitTestVisible = false;
            SnapsToDevicePixels = true;
            UseLayoutRounding = true;
            RenderOptions.SetEdgeMode(this, EdgeMode.Aliased);
            RebuildBrush();
        }

        public static readonly DependencyProperty SquareSizeProperty =
            DependencyProperty.Register("SquareSize", typeof(int), typeof(TransparencyCheckerboard), new PropertyMetadata(8, OnChanged));

        public static readonly DependencyProperty LightColourProperty =
            DependencyProperty.Register("LightColour", typeof(Color), typeof(TransparencyCheckerboard), new PropertyMetadata(Color.FromRgb(0xFF, 0xFF, 0xFF), OnChanged));

        public static readonly DependencyProperty DarkColourProperty =
            DependencyProperty.Register("DarkColour", typeof(Color), typeof(TransparencyCheckerboard), new PropertyMetadata(Color.FromRgb(0xCC, 0xCC, 0xCC), OnChanged));

        public static readonly DependencyProperty ShownProperty =
            DependencyProperty.Register("Shown", typeof(bool), typeof(TransparencyCheckerboard), new PropertyMetadata(true, OnChanged));

        // The units of the element (the pixels of the image, as the check is in the grid of the film, which the zoom scales) that a unit of the window
        // is: the scale of the screen over the zoom of the film. The squares are SquareSize units of the window whatever the zoom.
        public static readonly DependencyProperty UnitsPerPixelProperty =
            DependencyProperty.Register("UnitsPerPixel", typeof(double), typeof(TransparencyCheckerboard), new PropertyMetadata(1.0, OnChanged));

        public double UnitsPerPixel
        {
            get { return (double)GetValue(UnitsPerPixelProperty); }
            set { SetValue(UnitsPerPixelProperty, value); }
        }

        // The size of a square in units of the window (the pixels at a Windows scale of 100%)
        public int SquareSize
        {
            get { return (int)GetValue(SquareSizeProperty); }
            set { SetValue(SquareSizeProperty, value); }
        }

        public Color LightColour
        {
            get { return (Color)GetValue(LightColourProperty); }
            set { SetValue(LightColourProperty, value); }
        }

        public Color DarkColour
        {
            get { return (Color)GetValue(DarkColourProperty); }
            set { SetValue(DarkColourProperty, value); }
        }

        // Whether the check is drawn (the toggle of the viewer); if not, the cell takes the background that is behind it
        public bool Shown
        {
            get { return (bool)GetValue(ShownProperty); }
            set { SetValue(ShownProperty, value); }
        }

        // TransparencyCheckerboard Private Methods
        private static void OnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            ((TransparencyCheckerboard)d).RebuildBrush();
        }

        private void RebuildBrush()
        {
            if (!Shown)
            {
                Background = null;
                return;
            }
            double size = Math.Max(1, SquareSize) * Math.Max(1e-6, UnitsPerPixel);
            SolidColorBrush light = new SolidColorBrush(LightColour);
            SolidColorBrush dark = new SolidColorBrush(DarkColour);
            light.Freeze();
            dark.Freeze();
            DrawingGroup tile = new DrawingGroup();
            tile.Children.Add(new GeometryDrawing(light, null, new RectangleGeometry(new Rect(0, 0, 2 * size, 2 * size))));
            tile.Children.Add(new GeometryDrawing(dark, null, new RectangleGeometry(new Rect(size, 0, size, size))));
            tile.Children.Add(new GeometryDrawing(dark, null, new RectangleGeometry(new Rect(0, size, size, size))));
            // (the tile is in units of the grid of the film, sized from the zoom: the squares keep their size on the screen)
            DrawingBrush brush = new DrawingBrush(tile);
            brush.TileMode = TileMode.Tile;
            brush.ViewportUnits = BrushMappingMode.Absolute;
            brush.Viewport = new Rect(0, 0, 2 * size, 2 * size);
            brush.ViewboxUnits = BrushMappingMode.Absolute;
            brush.Viewbox = new Rect(0, 0, 2 * size, 2 * size);
            brush.Freeze();
            Background = brush;
        }
    }
}
