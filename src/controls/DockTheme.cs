// (not in pbrt-v4) DockTheme.cs
//
// The colours of the docked and floating panels and of the controls of the programs (the menus, the fields, the sliders, the rulers):
//   - Light (the first scheme, and the one when none is chosen): a light theme in the manner of the light themes of Adobe Photoshop and
//     Visual Studio (light grey panels, a strip of tabs a shade darker, the selected tab as light as its panel with a line of the accent
//     colour above it, a thin accent border around a floating window);
//   - DarkPlus and LightPlus: the themes "Dark+" and "Light+" of Visual Studio Code (dark editor, side bar and tabs, an activity bar, a
//     blue status bar).
// The scheme is chosen with DockSchemeChoice.Choose(), once, before anything of the program is made: the colours are made when DockTheme is
// first used, and are the same from then on (a program that changes its scheme starts again).
// The templates of the controls that are XAML in a string are written with the colours of the Light scheme where a colour is not one of the
// ones that change, and with @Name@ where it is: DockTheme.Retint() puts the colours of the scheme in their place.

using System;
using System.Windows;
using System.Windows.Media;

namespace controls
{
    // DockScheme Definition
    public enum DockScheme
    {
        Light,
        DarkPlus,
        LightPlus
    }

    // DockSchemeChoice Definition: the scheme that DockTheme is made in (a class of its own, because DockTheme is made as soon as one of
    // its members is used, the method that chooses included)
    public static class DockSchemeChoice
    {
        public static DockScheme Chosen { get; private set; } = DockScheme.Light;

        public static void Choose(DockScheme scheme)
        {
            Chosen = scheme;
        }
    }

    // DockTheme Definition
    public static class DockTheme
    {
        // Whether the panels are translucent, to show the acrylic backdrop of the window (Windows 11 22H2 and later; see
        // WindowBackdropHelper). Elsewhere they are solid
        public static readonly bool Translucent = OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22621);
        public static readonly DockScheme Scheme;
        // Whether the colours are those of a dark scheme (the title bar of the window and the menus of the system are dark then)
        public static readonly bool Dark;
        // The tint of the acrylic of the menus and the flyouts, as the system takes it: alpha, blue, green and red
        public static readonly uint GlassTint;

        // The body of a panel, and the tab that is selected
        public static readonly Brush Panel;
        // The same, solid (what is shown over the film)
        public static readonly Brush PanelSolid;
        // The strip of tabs of a group, and the tabs that are not selected
        public static readonly Brush Strip;
        // (laid over the strip it adds up to the colour of the body below it, so the selected tab joins the body)
        public static readonly Brush TabSelected;
        // (a tab of the title bar under the cursor)
        public static readonly Brush TabHover;
        public static readonly Brush TabIdle = Brushes.Transparent;
        // The text of a panel, and its secondary text
        public static readonly Brush Text;
        public static readonly Brush TextDim;
        // The accent: the line over the selected tab and the border of a floating window
        public static readonly Brush Accent;
        // The ground of the image: a soft light that falls off to the edges, with the backdrop of the window showing through
        public static readonly Brush FilmGround;
        // The bars of the window (the toolbar, the status bar) and the dividers between the panels and the film: one colour, translucent
        public static readonly Brush Bar;
        public static readonly Brush Splitter;
        // The bars that come over the film (the tools and the zoom bar)
        public static readonly Brush Floating;
        // What the film is shown on
        public static readonly Brush Canvas;
        // A button of the strips and toolbars under the cursor, and one that is on
        public static readonly Brush Hover;
        // The small buttons of the panels and over the film: the buttons of the toolbar, the same under the cursor and when pressed
        public static readonly Brush ButtonHover;
        public static readonly Brush ButtonPressed;
        public static readonly Brush Checked;
        // The card of a light group, and its line
        public static readonly Brush Card;
        public static readonly Brush CardLine;
        // The place a dragged panel would go to
        public static readonly Brush DropFill;
        public static readonly Brush DropStroke;

        // The colours that are not brushes (the ends of the animations of the buttons, the drawing of the menus of the system)
        public static readonly Color TextColor;
        public static readonly Color TextDimColor;
        public static readonly Color AccentColor;
        public static readonly Color ButtonHoverColor;
        public static readonly Color ButtonHoverClearColor;
        public static readonly Color ButtonPressedColor;
        public static readonly Color CheckedColor;
        public static readonly Color MenuGutterColor;
        public static readonly Color MenuSeparatorColor;
        public static readonly Color MenuDisabledColor;
        public static readonly Color KeycapColor;

        // The menus, the fields, the sliders, the tips, the lists, the rulers and the guides of the docks
        public static readonly Brush MenuAcrylic;
        public static readonly Brush FieldFill;
        public static readonly Brush FieldFillHover;
        public static readonly Brush FieldEdge;
        public static readonly Brush FieldEdgeHover;
        public static readonly Brush Tint;
        public static readonly Brush Idle;
        public static readonly Brush Grip;
        public static readonly Brush GuideBackdrop;
        public static readonly Brush GuideFace;
        public static readonly Brush RulerBack;
        public static readonly Brush RulerEdge;
        public static readonly Brush RulerTick;
        public static readonly Brush RulerMajorTick;
        public static readonly Brush ToolTipFill;
        public static readonly Brush ToolbarSeparator;
        public static readonly Brush StatusFill;

        // The parts that Visual Studio Code has and the first scheme has not: the activity bar (the strip of icons at the left), the status bar
        // that is blue, and the tint of the list that is selected
        public static readonly Brush ActivityBar;
        public static readonly Brush ActivityIcon;
        public static readonly Brush ActivityIconActive;
        public static readonly Brush ActivityHover;
        public static readonly Brush StatusBar;
        public static readonly Brush StatusBarText;
        public static readonly Brush StatusBarHover;
        public static readonly Brush ListSelected;
        // (the title bar of the window)
        public static readonly Brush TitleBar;

        // The colours in the XAML of a template, as #AARRGGBB (see Retint)
        private static readonly string hexSeparator, hexMenuBorder, hexHover, hexHoverClear, hexPressed, hexText, hexTextDim, hexKeycap, hexSliderFace,
                                       hexSliderEdge, hexSliderTrack, hexToolTipLine, hexListFill, hexListLine, hexListHover, hexFieldFill,
                                       hexFieldFillHover, hexFieldEdge, hexFieldEdgeHover, hexAccent;

        // The colours of a scheme, as 0xRRGGBB, and their alphas where the panels are translucent
        private sealed class Palette
        {
            public uint Panel, PanelAlpha, Strip, StripAlpha, TabSelected, TabSelectedAlpha, TabHover, TabHoverAlpha, Text, TextDim, Accent, Bar, BarAlpha,
                        Floating, FloatingAlpha, Canvas, Hover, ButtonHover, ButtonPressed, Checked, Card, CardAlpha, CardLine, MenuBorder, MenuBorderAlpha,
                        MenuTint, MenuTintAlpha, MenuGutter, MenuSeparator, MenuDisabled, Keycap, Field, FieldAlpha, FieldHover, FieldEdge, FieldEdgeHover,
                        SliderFace, SliderEdge, SliderTrack, ToolTip, ToolTipLine, ListFill, ListLine, ListHover, RulerBack, RulerBackAlpha, RulerEdge,
                        RulerTick, RulerMajor, GuideBackdrop, GuideBackdropAlpha, GuideFace, GuideFaceAlpha, Tint, Idle, Grip, GripAlpha, StatusFill,
                        ToolbarSeparator, ActivityBar, ActivityIcon, ActivityIconActive, ActivityHover, StatusBar, StatusBarText, ListSelected, TitleBar,
                        ActivityBarAlpha, GroundLight, GroundMid, GroundEdge, GroundLightAlpha, GroundMidAlpha, GroundEdgeAlpha;
        }

        static DockTheme()
        {
            Scheme = DockSchemeChoice.Chosen;
            Dark = Scheme == DockScheme.DarkPlus;
            GlassTint = Dark ? 0xC81E1E1Eu : 0xB0F3F3F3u;
            Palette p = Scheme == DockScheme.DarkPlus ? MakeDarkPlus() : MakeLight(Scheme == DockScheme.LightPlus);
            bool t = Translucent;
            Panel = Make(t ? p.PanelAlpha : 0xff, p.Panel);
            PanelSolid = Make(0xff, p.Panel);
            Strip = Make(t ? p.StripAlpha : 0xff, p.Strip);
            TabSelected = Make(t ? p.TabSelectedAlpha : 0xff, p.TabSelected);
            TabHover = Make(p.TabHoverAlpha, p.TabHover);
            Text = Make(0xff, p.Text);
            TextDim = Make(0xff, p.TextDim);
            Accent = Make(0xff, p.Accent);
            Bar = Make(t ? p.BarAlpha : 0xff, p.Bar);
            Splitter = Bar;
            Floating = Make(t ? p.FloatingAlpha : 0xff, p.Floating);
            Canvas = Make(0xff, p.Canvas);
            Hover = Make(0xff, p.Hover);
            ButtonHover = Make(0xff, p.ButtonHover);
            ButtonPressed = Make(0xff, p.ButtonPressed);
            Checked = Make(0xff, p.Checked);
            Card = Make(t ? p.CardAlpha : 0xff, p.Card);
            CardLine = Make(0xff, p.CardLine);
            DropFill = Make(70, p.Accent);
            DropStroke = Make(0xff, p.Accent);
            TextColor = Rgb(0xff, p.Text);
            TextDimColor = Rgb(0xff, p.TextDim);
            AccentColor = Rgb(0xff, p.Accent);
            ButtonHoverColor = Rgb(0xff, p.ButtonHover);
            ButtonHoverClearColor = Rgb(0x00, p.ButtonHover);
            ButtonPressedColor = Rgb(0xff, p.ButtonPressed);
            CheckedColor = Rgb(0xff, p.Checked);
            MenuGutterColor = Rgb(0xff, p.MenuGutter);
            MenuSeparatorColor = Rgb(0xff, p.MenuSeparator);
            MenuDisabledColor = Rgb(0xff, p.MenuDisabled);
            KeycapColor = Rgb(0xff, p.Keycap);
            MenuAcrylic = t ? Make(p.MenuTintAlpha, p.MenuTint) : PanelSolid;
            FieldFill = Make(p.FieldAlpha, p.Field);
            FieldFillHover = Make(0xff, p.FieldHover);
            FieldEdge = Make(0xff, p.FieldEdge);
            FieldEdgeHover = Make(0xff, p.FieldEdgeHover);
            Tint = Make(0xff, p.Tint);
            Idle = Make(0xff, p.Idle);
            Grip = Make(p.GripAlpha, p.Grip);
            GuideBackdrop = Make(p.GuideBackdropAlpha, p.GuideBackdrop);
            GuideFace = Make(p.GuideFaceAlpha, p.GuideFace);
            RulerBack = Make(p.RulerBackAlpha, p.RulerBack);
            RulerEdge = Make(0xff, p.RulerEdge);
            RulerTick = Make(0xff, p.RulerTick);
            RulerMajorTick = Make(0xff, p.RulerMajor);
            ToolTipFill = Make(0xff, p.ToolTip);
            ToolbarSeparator = Make(0xff, p.ToolbarSeparator);
            StatusFill = Make(0xff, p.StatusFill);
            ActivityBar = Make(t && p.ActivityBarAlpha != 0 ? p.ActivityBarAlpha : 0xff, p.ActivityBar);
            ActivityIcon = Make(0xff, p.ActivityIcon);
            ActivityIconActive = Make(0xff, p.ActivityIconActive);
            ActivityHover = Make(0xff, p.ActivityHover);
            StatusBar = Make(t ? p.StripAlpha : 0xff, p.StatusBar);
            StatusBarText = Make(0xff, p.StatusBarText);
            StatusBarHover = Make(0x30, 0xffffff);
            ListSelected = Make(0xff, p.ListSelected);
            TitleBar = Make(0xff, p.TitleBar);
            FilmGround = MakeGround(p);

            hexSeparator = Hex(Rgb(0xff, p.MenuSeparator));
            hexMenuBorder = Hex(Rgb(p.MenuBorderAlpha, p.MenuBorder));
            hexHover = Hex(ButtonHoverColor);
            hexHoverClear = Hex(ButtonHoverClearColor);
            hexPressed = Hex(ButtonPressedColor);
            hexText = Hex(TextColor);
            hexTextDim = Hex(TextDimColor);
            hexKeycap = Hex(KeycapColor);
            hexSliderFace = Hex(Rgb(0xff, p.SliderFace));
            hexSliderEdge = Hex(Rgb(0xff, p.SliderEdge));
            hexSliderTrack = Hex(Rgb(0xff, p.SliderTrack));
            hexToolTipLine = Hex(Rgb(0xff, p.ToolTipLine));
            hexListFill = Hex(Rgb(0xff, p.ListFill));
            hexListLine = Hex(Rgb(0xff, p.ListLine));
            hexListHover = Hex(Rgb(0xff, p.ListHover));
            hexFieldFill = Hex(Rgb(p.FieldAlpha, p.Field));
            hexFieldFillHover = Hex(Rgb(0xff, p.FieldHover));
            hexFieldEdge = Hex(Rgb(0xff, p.FieldEdge));
            hexFieldEdgeHover = Hex(Rgb(0xff, p.FieldEdgeHover));
            hexAccent = Hex(AccentColor);
        }

        // The XAML of a template with the colours of the scheme in place of the names between @ and @: the separator of a menu (@Separator@),
        // the border of a menu (@MenuBorder@), the colour under the cursor (@Hover@, and @HoverClear@ for the same without its alpha), the
        // colour of what is pressed (@Pressed@), the text (@Text@, @TextDim@), the keycap (@Keycap@), the parts of a slider (@SliderFace@,
        // @SliderEdge@, @SliderTrack@), the line of a tip (@ToolTipLine@), of a list (@ListFill@, @ListLine@, @ListHover@) and of a field
        // (@FieldFill@, @FieldFillHover@, @FieldEdge@, @FieldEdgeHover@), and the accent (@Accent@)
        public static string Retint(string xaml)
        {
            return xaml.Replace("@Separator@", hexSeparator).Replace("@MenuBorder@", hexMenuBorder).Replace("@HoverClear@", hexHoverClear)
                       .Replace("@Hover@", hexHover).Replace("@Pressed@", hexPressed).Replace("@TextDim@", hexTextDim).Replace("@Text@", hexText)
                       .Replace("@Keycap@", hexKeycap).Replace("@SliderFace@", hexSliderFace).Replace("@SliderEdge@", hexSliderEdge)
                       .Replace("@SliderTrack@", hexSliderTrack).Replace("@ToolTipLine@", hexToolTipLine).Replace("@ListFill@", hexListFill)
                       .Replace("@ListLine@", hexListLine).Replace("@ListHover@", hexListHover).Replace("@FieldFillHover@", hexFieldFillHover)
                       .Replace("@FieldFill@", hexFieldFill).Replace("@FieldEdgeHover@", hexFieldEdgeHover).Replace("@FieldEdge@", hexFieldEdge)
                       .Replace("@Accent@", hexAccent);
        }

        // A colour as #AARRGGBB
        public static string Hex(Color color)
        {
            return "#" + color.A.ToString("X2") + color.R.ToString("X2") + color.G.ToString("X2") + color.B.ToString("X2");
        }

        // A brush of a colour, that is frozen
        public static Brush Of(Color color)
        {
            SolidColorBrush brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }

        private static Color Rgb(uint alpha, uint rgb)
        {
            return Color.FromArgb((byte)alpha, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
        }

        private static Brush Make(uint alpha, uint rgb)
        {
            return Of(Rgb(alpha, rgb));
        }

        // The scheme "Light": the colours that the programs have had from the start (the other schemes change the ones they must)
        private static Palette MakeLight(bool visualStudioCode)
        {
            Palette p = new Palette();
            p.Panel = 0xf3f3f3; p.PanelAlpha = 0xb4;
            p.Strip = 0xeeeef2; p.StripAlpha = 0x8c;
            p.TabSelected = 0xf8f8f8; p.TabSelectedAlpha = 0x58;
            p.TabHover = 0x000000; p.TabHoverAlpha = 0x28;
            p.Text = 0x1e1e1e; p.TextDim = 0x5a5a5a;
            p.Accent = 0x0078d4;
            p.Bar = 0xeeeef2; p.BarAlpha = 0x8c;
            p.Floating = 0xf3f3f3; p.FloatingAlpha = 0xb8;
            p.Canvas = 0xbebebe;
            p.Hover = 0xd6d6dc;
            p.ButtonHover = 0xc9def5; p.ButtonPressed = 0xa8ccf0; p.Checked = 0xc9e0f5;
            p.Card = 0xffffff; p.CardAlpha = 0xc8; p.CardLine = 0xd0d0d7;
            p.MenuBorder = 0x000000; p.MenuBorderAlpha = 0x26;
            p.MenuTint = 0xffffff; p.MenuTintAlpha = 0x08;
            p.MenuGutter = 0xf5f5f8; p.MenuSeparator = 0xd0d0d7; p.MenuDisabled = 0x8c8c94; p.Keycap = 0xfafafa;
            p.Field = 0xffffff; p.FieldAlpha = 0xf2; p.FieldHover = 0xffffff; p.FieldEdge = 0xd6d7de; p.FieldEdgeHover = 0xc4c5ce;
            p.SliderFace = 0xffffff; p.SliderEdge = 0x6b6b73; p.SliderTrack = 0xc4c4cc;
            p.ToolTip = 0xffffff; p.ToolTipLine = 0xd0d0d7;
            p.ListFill = 0xfcfcfe; p.ListLine = 0xe0e1e7; p.ListHover = 0xededf1;
            p.RulerBack = 0xeeeef2; p.RulerBackAlpha = 0x8c; p.RulerEdge = 0xc4c6d2; p.RulerTick = 0x9a9caa; p.RulerMajor = 0x5a5a5a;
            p.GuideBackdrop = 0xffffff; p.GuideBackdropAlpha = 232; p.GuideFace = 0xffffff; p.GuideFaceAlpha = 240;
            p.Tint = 0xe9eff7; p.Idle = 0x8a96a4; p.Grip = 0x1e1e1e; p.GripAlpha = 0x9e;
            p.StatusFill = 0xbbd9f3; p.ToolbarSeparator = 0xcccedb;
            p.ActivityBar = 0xeeeef2; p.ActivityBarAlpha = 0x8c; p.ActivityIcon = 0x5a5a5a; p.ActivityIconActive = 0x1e1e1e; p.ActivityHover = 0xd6d6dc;
            p.StatusBar = 0xeeeef2; p.StatusBarText = 0x1e1e1e;
            p.ListSelected = 0xc9def5; p.TitleBar = 0xeeeef2;
            p.GroundLight = 0xffffff; p.GroundLightAlpha = 0x66; p.GroundMid = 0xc8ccd6; p.GroundMidAlpha = 0x40; p.GroundEdge = 0x707888; p.GroundEdgeAlpha = 0x70;
            if (visualStudioCode)
            {
                // "Light+": the editor and the side bar of Visual Studio Code in its light theme, with the activity bar that stays dark and the
                // status bar in blue
                p.Strip = 0xececec; p.TabSelected = 0xffffff; p.TabSelectedAlpha = 0xb0;
                p.Text = 0x1f1f1f; p.TextDim = 0x616161;
                p.Accent = 0x005fb8;
                p.Bar = 0xdddddd; p.Canvas = 0xd4d4d4;
                p.Hover = 0xe0e0e0; p.ButtonHover = 0xe4e6f1; p.ButtonPressed = 0xcfd3e6; p.Checked = 0xdcdfef;
                p.CardLine = 0xd4d4d4; p.MenuSeparator = 0xd4d4d4; p.ListHover = 0xe8e8e8; p.ListSelected = 0xe4e6f1;
                p.ActivityBar = 0xececec; p.ActivityBarAlpha = 0x8c; p.ActivityIcon = 0x616161; p.ActivityIconActive = 0x1f1f1f; p.ActivityHover = 0xdcdcdc;
                p.StatusBar = 0x007acc; p.StatusBarText = 0xffffff; p.TitleBar = 0xdddddd; p.StatusFill = 0x4aa3e0;
            }
            return p;
        }

        // The scheme "Dark+" of Visual Studio Code: the side bar and the strip of tabs #252526, the editor (here, the panels over the film)
        // #1e1e1e, the activity bar #333333, the status bar #007acc, the text #cccccc
        private static Palette MakeDarkPlus()
        {
            Palette p = new Palette();
            p.Panel = 0x252526; p.PanelAlpha = 0x78;
            p.Strip = 0x1b1b1c; p.StripAlpha = 0x60;
            p.TabSelected = 0x2d2d30; p.TabSelectedAlpha = 0x80;
            p.TabHover = 0xffffff; p.TabHoverAlpha = 0x14;
            p.Text = 0xcccccc; p.TextDim = 0x9d9d9d;
            p.Accent = 0x3794ff;
            p.Bar = 0x2b2b2d; p.BarAlpha = 0x78;
            p.Floating = 0x2d2d30; p.FloatingAlpha = 0xa0;
            p.Canvas = 0x1b1b1c;
            p.Hover = 0x2a2d2e;
            p.ButtonHover = 0x3a3d41; p.ButtonPressed = 0x094771; p.Checked = 0x04395e;
            p.Card = 0x2d2d30; p.CardAlpha = 0x90; p.CardLine = 0x3c3c3c;
            p.MenuBorder = 0x454545; p.MenuBorderAlpha = 0xff;
            p.MenuTint = 0x1e1e1e; p.MenuTintAlpha = 0x40;
            p.MenuGutter = 0x2d2d30; p.MenuSeparator = 0x454545; p.MenuDisabled = 0x6d6d6d; p.Keycap = 0x333337;
            p.Field = 0x3c3c3c; p.FieldAlpha = 0xf2; p.FieldHover = 0x45454a; p.FieldEdge = 0x4a4a4e; p.FieldEdgeHover = 0x5a5a5f;
            p.SliderFace = 0xcccccc; p.SliderEdge = 0x858585; p.SliderTrack = 0x4a4a4e;
            p.ToolTip = 0x252526; p.ToolTipLine = 0x454545;
            p.ListFill = 0x252526; p.ListLine = 0x454545; p.ListHover = 0x2a2d2e;
            p.RulerBack = 0x2d2d30; p.RulerBackAlpha = 0x80; p.RulerEdge = 0x454545; p.RulerTick = 0x6e6e6e; p.RulerMajor = 0xa0a0a0;
            p.GuideBackdrop = 0x1e1e1e; p.GuideBackdropAlpha = 232; p.GuideFace = 0x2d2d30; p.GuideFaceAlpha = 240;
            p.Tint = 0x2a2d2e; p.Idle = 0x858585; p.Grip = 0xd4d4d4; p.GripAlpha = 0x9e;
            p.StatusFill = 0x0a5a9e; p.ToolbarSeparator = 0x454545;
            p.ActivityBar = 0x333333; p.ActivityBarAlpha = 0x90; p.ActivityIcon = 0x858585; p.ActivityIconActive = 0xffffff; p.ActivityHover = 0x3c3c3c;
            p.StatusBar = 0x007acc; p.StatusBarText = 0xffffff;
            p.ListSelected = 0x37373d; p.TitleBar = 0x3c3c3c;
            p.GroundLight = 0x3a3a3d; p.GroundLightAlpha = 0x66; p.GroundMid = 0x262628; p.GroundMidAlpha = 0x60; p.GroundEdge = 0x101012; p.GroundEdgeAlpha = 0x90;
            return p;
        }

        private static Brush MakeGround(Palette p)
        {
            RadialGradientBrush brush = new RadialGradientBrush();
            brush.Center = new Point(0.5, 0.45);
            brush.GradientOrigin = new Point(0.5, 0.35);
            brush.RadiusX = 0.85;
            brush.RadiusY = 0.85;
            brush.GradientStops.Add(new GradientStop(Rgb(p.GroundLightAlpha, p.GroundLight), 0));
            brush.GradientStops.Add(new GradientStop(Rgb(p.GroundMidAlpha, p.GroundMid), 0.55));
            brush.GradientStops.Add(new GradientStop(Rgb(p.GroundEdgeAlpha, p.GroundEdge), 1));
            brush.Freeze();
            return brush;
        }
    }
}
