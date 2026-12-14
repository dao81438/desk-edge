using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Shapes;

namespace DesktopPanel;

// A common 20-unit grid keeps the icons independent of installed symbol fonts.
internal static class PanelIcons
{
    internal static Path Draw(string id, Control? owner = null)
    {
        var data = id switch
        {
            "snippet" => "M5,2 H15 V18 L10,14 5,18 Z M8,6 H12 M8,9 H11",
            "timer" => "M10,5 A6.5,6.5 0 1 1 9.99,5 Z M8,2 H12 M10,2 V5 M15,6 L17,4 M10,11 L13,8",
            "calendar" => "M3,4 H17 V17 H3 Z M3,8 H17 M7,2 V6 M13,2 V6 M7,11 h1 M11,11 h1 M7,14 h1",
            "editor" => "M3,17 L4,13 14,3 17,6 7,16 Z M12,5 L15,8 M11,17 H17",
            "clock" => "M10,2 A8,8 0 1 1 9.99,2 Z M10,5 V10 L13,12",
            "developer" => "M5.5,5.5 L1.5,10 5.5,14.5 M14.5,5.5 L18.5,10 14.5,14.5 M12,3 L8,17",
            "media" => "M7,14.5 V5 L17,2.5 V12 M7,8 L17,5.5 M7,14.5 a2.8,2.4 0 1 1 -0.01,-0.1 Z M17,12 a2.8,2.4 0 1 1 -0.01,-0.1 Z",
            "audio" => "M2,7 H5 L10,3 V17 L5,13 H2 Z M13,7 Q16,10 13,13 M16,4 Q21,10 16,16",
            "shortcuts" => "M3,4 L9,10 3,16 M10,16 H18",
            "connections" => "M1.5,7 Q10,-1 18.5,7 M4.5,10 Q10,4.5 15.5,10 M7.5,13 Q10,10.5 12.5,13 M10,16 v0.3",
            "device" => "M4,4 H16 V16 H4 Z M8,8 H12 V12 H8 Z M8,2 V4 M12,2 V4 M8,16 V18 M12,16 V18 M2,8 H4 M2,12 H4 M16,8 H18 M16,12 H18",
            _ => "M3,3 H8 V8 H3 Z M12,3 H17 V8 H12 Z M3,12 H8 V17 H3 Z M12,14.5 H18 M15,11.5 V17.5",
        };
        var icon = new Path
        {
            Data = Geometry.Parse(data), Width = 20, Height = 20, StrokeThickness = 1.55,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
        };
        if (owner is null)
            icon.SetResourceReference(Shape.StrokeProperty, "Accent");
        else
            icon.SetBinding(Shape.StrokeProperty, new Binding(nameof(Control.Foreground)) { Source = owner });
        return icon;
    }
}
