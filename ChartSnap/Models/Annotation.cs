using System.Windows;
using System.Windows.Media;

namespace ChartSnap.Models;

public enum AnnotationTool
{
    Pointer,
    Arrow,
    Rectangle,
    SpeechBubbleArrow,
    NumberedArrow,
    Text,
    Counter
}

public abstract class AnnotationBase
{
    public Point Start { get; set; }
    public Point End { get; set; }
    public bool IsSelected { get; set; }
    public Color AnnotationColor { get; set; } = Color.FromRgb(255, 255, 255);
    public double RotationAngle { get; set; } = 0.0;
    public string FontFamily { get; set; } = "Segoe UI";
}

public class ArrowAnnotation : AnnotationBase { }

public class RectangleAnnotation : AnnotationBase
{
    public string Text { get; set; } = "";
    public double BoxWidth { get; set; } = 0;
    public double BoxHeight { get; set; } = 0;
    public double AnnotationFontSize { get; set; } = 16;
}

public class SpeechBubbleArrowAnnotation : AnnotationBase
{
    public string Text { get; set; } = "";
    public double BoxWidth { get; set; } = 200;
    public double BoxHeight { get; set; } = 80;
    public double AnnotationFontSize { get; set; } = 16;
}

public class NumberedArrowAnnotation : AnnotationBase
{
    public int Number { get; set; }
}

public class TextAnnotation : AnnotationBase
{
    public string Text { get; set; } = "";
    public double BoxWidth { get; set; } = 180;
    public double BoxHeight { get; set; } = 60;
    public double AnnotationFontSize { get; set; } = 16;
}

public class CounterAnnotation : AnnotationBase
{
    public int Number { get; set; }
}
