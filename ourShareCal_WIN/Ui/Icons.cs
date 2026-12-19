using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Path = System.Windows.Shapes.Path;

namespace ourShareCal_WIN.Ui;

/// <summary>lucide 아이콘 (웹과 같은 모양). 데이터는 Icons.g.cs (tools/gen-icons.mjs 로 생성)</summary>
public static partial class Icons
{
    static readonly Dictionary<string, Geometry> Cache = [];

    static Geometry Geo(string name)
    {
        if (Cache.TryGetValue(name, out var g)) return g;
        g = Geometry.Parse(Data.TryGetValue(name, out var d) ? d : Data["Circle"]);
        g.Freeze();
        Cache[name] = g;
        return g;
    }

    /// <summary>선 아이콘 (24×24 를 size 로). stroke: 24 기준 선 굵기</summary>
    public static FrameworkElement Make(string name, double size, Color color, double stroke = 2)
    {
        var path = new Path
        {
            Data = Geo(name),
            Stroke = Palette.B(color),
            StrokeThickness = stroke,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
        };
        var canvas = new Canvas { Width = 24, Height = 24 };
        canvas.Children.Add(path);
        return new Viewbox { Width = size, Height = size, Child = canvas, IsHitTestVisible = false, SnapsToDevicePixels = true };
    }
}
