using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using ChartSnap.Helpers;
using ChartSnap.Models;

namespace ChartSnap.Views;

public partial class AnnotationWindow : Window
{
    private readonly BitmapSource _originalImage;
    private readonly string _filePath;
    private AnnotationTool _currentTool = AnnotationTool.Pointer;
    private readonly List<AnnotationBase> _annotations = new();
    private readonly List<UIElement> _annotationVisuals = new();

    private Point _dragStart;
    private bool _isDragging;
    private bool _isMoving;
    private int _movingIndex = -1;
    private Point _moveOffset;
    private int _counterNext = 1;
    private int _numberArrowNext = 1;

    // Color and font state
    private Color _currentAnnotationColor = Color.FromRgb(255, 255, 255);
    private double _currentFontSize = 16;
    private string _currentFontFamily = "Segoe UI";

    private const double StrokeWidth = 2.5;
    private const double ArrowHeadSize = 12;
    private const double CounterRadius = 14;
    private const double MinTextBoxWidth = 120;
    private const double MinTextBoxHeight = 42;
    private const double MaxTextBoxWidth = 420;
    private const double TextChromePadding = 2;
    private static readonly Thickness TextPadding = new(10, 6, 10, 6);
    private static readonly Thickness CalloutTextPadding = new(10, 7, 10, 7);
    private static readonly Thickness RectangleTextPadding = new(8, 5, 8, 5);

    // Temporary preview during drag
    private UIElement? _previewVisual;

    // Inline text editing
    private TextBox? _activeInlineEditor;
    private AnnotationBase? _editingAnnotation;
    private int _editingAnnotationIndex = -1;
    private double _inlineEditorMinWidth;
    private double _inlineEditorMinHeight;

    // Selection and adorners
    private int _selectedIndex = -1;
    private readonly List<UIElement> _selectionAdorners = new();

    // Resize state
    private bool _isResizing;
    private int _resizingIndex = -1;
    private string _resizeCorner = "";
    private Point _resizeStart;
    private double _resizeOrigW, _resizeOrigH;
    private Point _resizeOrigStart;
    private Point _resizeTransformCenter;
    private double _resizeTransformAngle;

    // Arrow-tip drag state (SpeechBubble)
    private bool _isDraggingArrowTip;
    private int _arrowTipDragIndex = -1;

    // Rotation state
    private bool _isRotating;
    private Point _rotationCenter;
    private double _rotationStartAngle;
    private int _rotatingIndex = -1;

    private const int InteractiveUpdateIntervalMs = 16;
    private long _lastVisualUpdateMs;

    public AnnotationWindow(BitmapSource image, string filePath)
    {
        InitializeComponent();
        _originalImage = image;
        _filePath = filePath;

        ScreenshotImage.Source = image;
        AnnotationCanvas.Width = image.PixelWidth;
        AnnotationCanvas.Height = image.PixelHeight;

        Loaded += (_, _) => Focus();
        AnnotationCanvas.MouseLeftButtonDown += (s, e) => { if (e.ClickCount == 2) Canvas_MouseDoubleClick(s, e); };
    }

    #region Helpers

    private static Brush BrushFromColor(Color c)
    {
        var brush = new SolidColorBrush(c);
        brush.Freeze();
        return brush;
    }

    private static Brush BrushFromColor(Color c, byte alpha)
    {
        var brush = new SolidColorBrush(Color.FromArgb(alpha, c.R, c.G, c.B));
        brush.Freeze();
        return brush;
    }

    private static Brush ContrastBrush(Color background)
    {
        var luminance = (0.299 * background.R + 0.587 * background.G + 0.114 * background.B) / 255.0;
        return luminance > 0.58 ? Brushes.Black : Brushes.White;
    }

    private static FontFamily SafeFontFamily(string? family)
    {
        return new FontFamily(string.IsNullOrWhiteSpace(family) ? "Segoe UI" : family);
    }

    private static void ApplySharpTextRendering(DependencyObject element)
    {
        TextOptions.SetTextFormattingMode(element, TextFormattingMode.Display);
        TextOptions.SetTextRenderingMode(element, TextRenderingMode.ClearType);
        RenderOptions.SetClearTypeHint(element, ClearTypeHint.Enabled);
    }

    private static void ApplyTextMetrics(TextBlock textBlock, double fontSize)
    {
        ApplySharpTextRendering(textBlock);
        textBlock.LineHeight = Math.Ceiling(fontSize * 1.22);
        textBlock.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
    }

    private static Size MeasureTextBoxContent(
        string text,
        double fontSize,
        string fontFamily,
        double minWidth,
        double minHeight,
        Thickness padding)
    {
        var measureText = string.IsNullOrWhiteSpace(text) ? "Text" : text;
        var textBlock = new TextBlock
        {
            Text = measureText,
            FontSize = fontSize,
            FontFamily = SafeFontFamily(fontFamily),
            FontWeight = FontWeights.SemiBold,
            TextWrapping = TextWrapping.Wrap,
            Padding = padding
        };
        ApplyTextMetrics(textBlock, fontSize);

        var maxContentWidth = Math.Max(MinTextBoxWidth, MaxTextBoxWidth - TextChromePadding * 2);
        textBlock.Measure(new Size(maxContentWidth, double.PositiveInfinity));

        var width = Math.Clamp(
            Math.Ceiling(textBlock.DesiredSize.Width + TextChromePadding * 2),
            minWidth,
            MaxTextBoxWidth);

        textBlock.Measure(new Size(Math.Max(1, width - TextChromePadding * 2), double.PositiveInfinity));
        var height = Math.Max(
            minHeight,
            Math.Ceiling(textBlock.DesiredSize.Height + TextChromePadding * 2));

        return new Size(width, height);
    }

    private static Point RotatePoint(Point point, Point center, double angleDegrees)
    {
        if (Math.Abs(angleDegrees) < 0.1)
            return point;

        var radians = angleDegrees * Math.PI / 180.0;
        var cos = Math.Cos(radians);
        var sin = Math.Sin(radians);
        var dx = point.X - center.X;
        var dy = point.Y - center.Y;

        return new Point(
            center.X + dx * cos - dy * sin,
            center.Y + dx * sin + dy * cos);
    }

    private Point ToAnnotationSpace(Point canvasPoint, AnnotationBase ann)
    {
        return ToAnnotationSpace(canvasPoint, GetAnnotationCenter(ann), ann.RotationAngle);
    }

    private static Point ToAnnotationSpace(Point canvasPoint, Point center, double angleDegrees)
    {
        return RotatePoint(canvasPoint, center, -angleDegrees);
    }

    private Point GetAnnotationCenter(AnnotationBase ann)
    {
        if (ann is CounterAnnotation)
            return ann.Start;
        if (ann is TextAnnotation text)
            return new Point(text.Start.X + text.BoxWidth / 2, text.Start.Y + text.BoxHeight / 2);
        if (ann is RectangleAnnotation or SpeechBubbleArrowAnnotation)
        {
            var bounds = GetAnnotationBounds(ann);
            return new Point(bounds.X + bounds.Width / 2, bounds.Y + bounds.Height / 2);
        }
        return new Point((ann.Start.X + ann.End.X) / 2, (ann.Start.Y + ann.End.Y) / 2);
    }

    private Rect GetAnnotationBounds(AnnotationBase ann)
    {
        if (ann is TextAnnotation t)
            return new Rect(t.Start.X, t.Start.Y, t.BoxWidth, t.BoxHeight);
        if (ann is SpeechBubbleArrowAnnotation s)
        {
            var boxX = s.Start.X - s.BoxWidth / 2;
            var boxY = s.Start.Y - s.BoxHeight / 2;
            var r = new Rect(boxX, boxY, s.BoxWidth, s.BoxHeight);
            r.Union(s.End);
            return r;
        }
        if (ann is CounterAnnotation)
            return new Rect(ann.Start.X - CounterRadius, ann.Start.Y - CounterRadius, CounterRadius * 2, CounterRadius * 2);

        if (ann is RectangleAnnotation ra)
        {
             var rx = Math.Min(ra.Start.X, ra.End.X);
             var ry = Math.Min(ra.Start.Y, ra.End.Y);
             // Use BoxWidth if set (from resize/autosize), otherwise fallback to coord distance
             var rw = ra.BoxWidth > 0 ? ra.BoxWidth : Math.Abs(ra.End.X - ra.Start.X);
             var rh = ra.BoxHeight > 0 ? ra.BoxHeight : Math.Abs(ra.End.Y - ra.Start.Y);
             return new Rect(rx, ry, rw, rh);
        }

        var x = Math.Min(ann.Start.X, ann.End.X);
        var y = Math.Min(ann.Start.Y, ann.End.Y);
        var w = Math.Max(Math.Abs(ann.End.X - ann.Start.X), 10);
        var h = Math.Max(Math.Abs(ann.End.Y - ann.Start.Y), 10);
        return new Rect(x, y, w, h);
    }

    private UIElement ApplyRotation(UIElement visual, AnnotationBase ann)
    {
        visual.RenderTransform = CreateAnnotationTransform(ann);
        return visual;
    }

    private TransformGroup CreateAnnotationTransform(AnnotationBase ann, double translateX = 0, double translateY = 0)
    {
        var group = new TransformGroup();
        if (Math.Abs(ann.RotationAngle) >= 0.1)
        {
            var center = GetAnnotationCenter(ann);
            group.Children.Add(new RotateTransform(ann.RotationAngle, center.X, center.Y));
        }
        group.Children.Add(new TranslateTransform(translateX, translateY));
        return group;
    }

    private bool ShouldSkipVisualRefresh(bool force = false)
    {
        if (force)
        {
            _lastVisualUpdateMs = Environment.TickCount64;
            return false;
        }

        var now = Environment.TickCount64;
        if (now - _lastVisualUpdateMs < InteractiveUpdateIntervalMs)
            return true;

        _lastVisualUpdateMs = now;
        return false;
    }

    private void ResetVisualRefreshThrottle()
    {
        _lastVisualUpdateMs = 0;
    }

    private void ReplaceAnnotationVisual(int index)
    {
        var ann = _annotations[index];
        AnnotationCanvas.Children.Remove(_annotationVisuals[index]);
        var newVisual = ApplyRotation(RecreateVisual(ann), ann);
        _annotationVisuals[index] = newVisual;
        AnnotationCanvas.Children.Add(newVisual);
    }

    #endregion

    #region Tool Selection

    private void Tool_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not ToggleButton btn) return;
        var toolName = btn.Tag?.ToString() ?? "Pointer";
        _currentTool = Enum.Parse<AnnotationTool>(toolName);

        foreach (var child in ToolPanel.Children)
        {
            if (child is ToggleButton other && other != btn)
                other.IsChecked = false;
        }
        btn.IsChecked = true;

        if (_currentTool != AnnotationTool.Pointer)
            ClearSelection();
    }

    private void SetToolToPointer()
    {
        _currentTool = AnnotationTool.Pointer;
        PointerTool.IsChecked = true;
        foreach (var child in ToolPanel.Children)
        {
            if (child is ToggleButton other && other != PointerTool)
                other.IsChecked = false;
        }
    }

    #endregion

    #region Color & Font

    private void Color_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.RadioButton rb || rb.Tag is not string hex) return;
        _currentAnnotationColor = (Color)ColorConverter.ConvertFromString(hex);

        if (_selectedIndex >= 0 && _selectedIndex < _annotations.Count)
        {
            _annotations[_selectedIndex].AnnotationColor = _currentAnnotationColor;
            RefreshSelectedVisual();
        }
    }

    private void FontSizeCombo_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (FontSizeCombo?.SelectedItem is not ComboBoxItem item ||
            !double.TryParse(item.Content?.ToString(), out var size)) return;
        _currentFontSize = size;

        if (_selectedIndex >= 0 && _selectedIndex < _annotations.Count)
        {
            var ann = _annotations[_selectedIndex];
            if (ann is TextAnnotation ta) ta.AnnotationFontSize = size;
            else if (ann is SpeechBubbleArrowAnnotation sa) sa.AnnotationFontSize = size;
            else if (ann is RectangleAnnotation ra) ra.AnnotationFontSize = size;
            else return;
            RefreshSelectedVisual();
        }
    }

    private void FontFamilyCombo_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (FontFamilyCombo?.SelectedItem is not ComboBoxItem item || item.Content is not string family) return;
        _currentFontFamily = family;

        if (_selectedIndex >= 0 && _selectedIndex < _annotations.Count)
        {
            _annotations[_selectedIndex].FontFamily = family;
            RefreshSelectedVisual();
        }
    }

    private void RefreshSelectedVisual()
    {
        if (_selectedIndex < 0 || _selectedIndex >= _annotations.Count) return;
        ReplaceAnnotationVisual(_selectedIndex);
        ShowSelectionAdorners(_selectedIndex);
    }

    #endregion

    #region Canvas Mouse Handling

    private void Canvas_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        // If inline editor is active...
        if (_activeInlineEditor != null)
        {
            // If user clicked INSIDE the textbox, let it handle the event
            if (e.OriginalSource == _activeInlineEditor || 
                (e.OriginalSource is DependencyObject dep && _activeInlineEditor.IsAncestorOf(dep)))
            {
                return;
            }
            
            // Otherwise commit
            CommitInlineEdit();
            return;
        }

        var pos = e.GetPosition(AnnotationCanvas);

        // Check rotation handle hit
        if (_selectedIndex >= 0)
        {
            var rotHit = HitTestRotationHandle(pos);
            if (rotHit)
            {
                StartRotation(pos);
                return;
            }

            // Check resize handle hit
            var resizeCorner = HitTestResizeHandles(pos);
            if (!string.IsNullOrEmpty(resizeCorner))
            {
                StartResize(pos, resizeCorner);
                return;
            }
        }

        // Pointer mode: select or move
        if (_currentTool == AnnotationTool.Pointer)
        {
            var hitIndex = HitTestAnnotation(pos);
            if (hitIndex >= 0)
            {
                var ann = _annotations[hitIndex];

                // Check if clicking near the arrow tip of a SpeechBubble
                if (ann is SpeechBubbleArrowAnnotation sa &&
                    (ToAnnotationSpace(pos, ann) - sa.End).Length < 20)
                {
                    // Start arrow-tip-only drag
                    SelectAnnotation(hitIndex);
                    _isDraggingArrowTip = true;
                    _arrowTipDragIndex = hitIndex;
                    ResetVisualRefreshThrottle();
                    AnnotationCanvas.CaptureMouse();
                    return;
                }

                SelectAnnotation(hitIndex);
                _isMoving = true;
                _movingIndex = hitIndex;
                _moveOffset = new Point(pos.X - ann.Start.X, pos.Y - ann.Start.Y);
                AnnotationCanvas.CaptureMouse();
            }
            else
            {
                ClearSelection();
            }
            return;
        }

        // Single-click placement tools
        if (_currentTool == AnnotationTool.Counter)
        {
            PlaceCounter(pos);
            return;
        }
        if (_currentTool == AnnotationTool.Text)
        {
            PlaceText(pos);
            return;
        }

        // Drag-based tools
        _dragStart = pos;
        _isDragging = true;
        ResetVisualRefreshThrottle();
        AnnotationCanvas.CaptureMouse();
    }

    private void Canvas_MouseMove(object sender, MouseEventArgs e)
    {
        var pos = e.GetPosition(AnnotationCanvas);

        if (_isRotating && _rotatingIndex >= 0)
        {
            UpdateRotation(pos);
            return;
        }

        if (_isResizing && _resizingIndex >= 0)
        {
            UpdateResize(pos);
            return;
        }

        if (_isDraggingArrowTip && _arrowTipDragIndex >= 0)
        {
            UpdateSpeechBubbleArrowTip(pos);
            return;
        }

        if (_isMoving && _movingIndex >= 0)
        {
            MoveAnnotation(_movingIndex, pos);
            return;
        }

        if (!_isDragging) return;

        UpdateDragPreview(pos);
    }

    private void Canvas_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        AnnotationCanvas.ReleaseMouseCapture();
        var pos = e.GetPosition(AnnotationCanvas);

        if (_isRotating)
        {
            UpdateRotation(pos, force: true);
            _isRotating = false;
            _rotatingIndex = -1;
            if (_selectedIndex >= 0) ShowSelectionAdorners(_selectedIndex);
            return;
        }

        if (_isDraggingArrowTip)
        {
            UpdateSpeechBubbleArrowTip(pos, force: true);
            _isDraggingArrowTip = false;
            _arrowTipDragIndex = -1;
            if (_selectedIndex >= 0) ShowSelectionAdorners(_selectedIndex);
            return;
        }

        if (_isResizing)
        {
            UpdateResize(pos, force: true);
            _isResizing = false;
            _resizingIndex = -1;
            if (_selectedIndex >= 0) ShowSelectionAdorners(_selectedIndex);
            return;
        }

        if (_isMoving)
        {
            _isMoving = false;

            if (_movingIndex >= 0)
            {
                var ann = _annotations[_movingIndex];
                var visual = _annotationVisuals[_movingIndex];
                TranslateTransform? transform = null;

                if (visual.RenderTransform is TransformGroup group)
                    transform = group.Children.OfType<TranslateTransform>().FirstOrDefault();
                else if (visual.RenderTransform is TranslateTransform tt)
                    transform = tt;

                if (transform != null && (Math.Abs(transform.X) > 0.5 || Math.Abs(transform.Y) > 0.5))
                {
                    ann.Start = new Point(ann.Start.X + transform.X, ann.Start.Y + transform.Y);
                    ann.End = new Point(ann.End.X + transform.X, ann.End.Y + transform.Y);

                    AnnotationCanvas.Children.Remove(visual);
                    var newVisual = ApplyRotation(RecreateVisual(ann), ann);
                    _annotationVisuals[_movingIndex] = newVisual;
                    AnnotationCanvas.Children.Add(newVisual);
                }
            }

            if (_selectedIndex >= 0) ShowSelectionAdorners(_selectedIndex);
            _movingIndex = -1;
            return;
        }

        if (!_isDragging) return;
        _isDragging = false;
        RemovePreview();

        var dist = (pos - _dragStart).Length;
        if (dist < 5) return;

        switch (_currentTool)
        {
            case AnnotationTool.Arrow:
                AddArrow(_dragStart, pos);
                break;
            case AnnotationTool.Rectangle:
                AddRectangle(_dragStart, pos);
                break;
            case AnnotationTool.SpeechBubbleArrow:
                AddSpeechBubbleArrow(_dragStart, pos);
                break;
            case AnnotationTool.NumberedArrow:
                AddNumberedArrow(_dragStart, pos);
                break;
        }

        if (_currentTool != AnnotationTool.Pointer)
            SetToolToPointer();
    }

    #endregion

    #region Annotation Creation

    private void AddArrow(Point start, Point end)
    {
        var ann = new ArrowAnnotation
        {
            Start = start,
            End = end,
            AnnotationColor = _currentAnnotationColor,
            FontFamily = _currentFontFamily
        };
        AddAnnotation(ann, CreateArrowVisual(ann));
    }

    private void AddRectangle(Point start, Point end)
    {
        var topLeft = new Point(Math.Min(start.X, end.X), Math.Min(start.Y, end.Y));
        var bottomRight = new Point(Math.Max(start.X, end.X), Math.Max(start.Y, end.Y));
        var ann = new RectangleAnnotation 
        { 
            Start = topLeft,
            End = bottomRight,
            AnnotationColor = _currentAnnotationColor,
            AnnotationFontSize = _currentFontSize,
            FontFamily = _currentFontFamily,
            BoxWidth = Math.Abs(end.X - start.X),
            BoxHeight = Math.Abs(end.Y - start.Y)
        };
        
        // Ensure min size for text
        if (ann.BoxWidth < 20) ann.BoxWidth = 100;
        if (ann.BoxHeight < 20) ann.BoxHeight = 50;

        AddAnnotation(ann, CreateRectangleVisual(ann));
    }

    private void AddSpeechBubbleArrow(Point start, Point end)
    {
        var initialSize = MeasureTextBoxContent("", _currentFontSize, _currentFontFamily, 200, 72, CalloutTextPadding);
        var ann = new SpeechBubbleArrowAnnotation
        {
            Start = start, End = end,
            AnnotationColor = _currentAnnotationColor,
            AnnotationFontSize = _currentFontSize,
            FontFamily = _currentFontFamily,
            BoxWidth = initialSize.Width,
            BoxHeight = initialSize.Height,
            Text = ""
        };
        // Add the arrow+box visual first (empty text), then overlay inline editor
        var visual = CreateSpeechBubbleVisual(ann);
        AddAnnotation(ann, visual);

        // Begin inline editing inside the box
        var boxX = ann.Start.X - ann.BoxWidth / 2;
        var boxY = ann.Start.Y - ann.BoxHeight / 2;
        _editingAnnotationIndex = _annotations.Count - 1;
        BeginInlineEdit(new Point(boxX, boxY), ann, ann.BoxWidth, ann.BoxHeight, ann.AnnotationFontSize, ann.AnnotationColor);
    }

    private void AddNumberedArrow(Point start, Point end)
    {
        var num = _numberArrowNext++;
        var ann = new NumberedArrowAnnotation { Start = start, End = end, Number = num, AnnotationColor = _currentAnnotationColor, FontFamily = _currentFontFamily };
        AddAnnotation(ann, CreateNumberedArrowVisual(ann));
    }

    private void PlaceCounter(Point pos)
    {
        var num = _counterNext++;
        var ann = new CounterAnnotation { Start = pos, End = pos, Number = num, AnnotationColor = _currentAnnotationColor, FontFamily = _currentFontFamily };
        AddAnnotation(ann, CreateCounterVisual(ann));
        SetToolToPointer();
    }

    private void PlaceText(Point pos)
    {
        var initialSize = MeasureTextBoxContent("", _currentFontSize, _currentFontFamily, 180, MinTextBoxHeight, TextPadding);
        var ann = new TextAnnotation
        {
            Start = pos, End = pos,
            AnnotationColor = _currentAnnotationColor,
            AnnotationFontSize = _currentFontSize,
            FontFamily = _currentFontFamily,
            BoxWidth = initialSize.Width,
            BoxHeight = initialSize.Height,
            Text = ""
        };
        var visual = CreateTextVisual(ann);
        AddAnnotation(ann, visual);

        _editingAnnotationIndex = _annotations.Count - 1;
        BeginInlineEdit(pos, ann, ann.BoxWidth, ann.BoxHeight, ann.AnnotationFontSize, ann.AnnotationColor);
        SetToolToPointer();
    }

    private void AddAnnotation(AnnotationBase annotation, UIElement visual)
    {
        visual = ApplyRotation(visual, annotation);
        _annotations.Add(annotation);
        _annotationVisuals.Add(visual);
        AnnotationCanvas.Children.Add(visual);
    }

    #endregion

    #region Inline Text Editing

    private void BeginInlineEdit(Point pos, AnnotationBase ann, double boxWidth, double boxHeight, double fontSize, Color color)
    {
        CommitInlineEdit();
        _editingAnnotation = ann;
        _inlineEditorMinWidth = Math.Clamp(boxWidth, MinTextBoxWidth, MaxTextBoxWidth);
        _inlineEditorMinHeight = Math.Max(MinTextBoxHeight, boxHeight);

        _activeInlineEditor = new TextBox
        {
            Width = _inlineEditorMinWidth,
            Height = _inlineEditorMinHeight,
            MinWidth = MinTextBoxWidth,
            MaxWidth = MaxTextBoxWidth,
            MinHeight = MinTextBoxHeight,
            FontSize = fontSize,
            FontFamily = SafeFontFamily(ann.FontFamily),
            Foreground = new SolidColorBrush(Colors.White),
            Background = new SolidColorBrush(Color.FromArgb(220, 18, 18, 18)),
            CaretBrush = Brushes.White,
            BorderBrush = new SolidColorBrush(Color.FromArgb(230, color.R, color.G, color.B)),
            BorderThickness = new Thickness(2),
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            Padding = ann is RectangleAnnotation ? RectangleTextPadding : ann is SpeechBubbleArrowAnnotation ? CalloutTextPadding : TextPadding,
            FontWeight = FontWeights.SemiBold,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };
        ApplySharpTextRendering(_activeInlineEditor);

        Canvas.SetLeft(_activeInlineEditor, pos.X);
        Canvas.SetTop(_activeInlineEditor, pos.Y);
        AnnotationCanvas.Children.Add(_activeInlineEditor);

        _activeInlineEditor.Focus();

        _activeInlineEditor.KeyDown += InlineEditor_KeyDown;
        _activeInlineEditor.TextChanged += InlineEditor_TextChanged;
        ResizeInlineEditorToContent();
    }

    private void InlineEditor_TextChanged(object sender, TextChangedEventArgs e)
    {
        ResizeInlineEditorToContent();
    }

    private void ResizeInlineEditorToContent()
    {
        if (_activeInlineEditor == null || _editingAnnotation == null)
            return;

        var padding = _editingAnnotation is RectangleAnnotation
            ? RectangleTextPadding
            : _editingAnnotation is SpeechBubbleArrowAnnotation
                ? CalloutTextPadding
                : TextPadding;

        var size = MeasureTextBoxContent(
            _activeInlineEditor.Text ?? "",
            _activeInlineEditor.FontSize,
            _activeInlineEditor.FontFamily.Source,
            _inlineEditorMinWidth,
            _inlineEditorMinHeight,
            padding);

        _activeInlineEditor.Width = size.Width;
        _activeInlineEditor.Height = size.Height;
    }

    private static void AutoSizeTextAnnotation(TextAnnotation ann)
    {
        if (string.IsNullOrWhiteSpace(ann.Text))
            return;

        var size = MeasureTextBoxContent(
            ann.Text,
            ann.AnnotationFontSize,
            ann.FontFamily,
            Math.Max(MinTextBoxWidth, ann.BoxWidth),
            Math.Max(MinTextBoxHeight, ann.BoxHeight),
            TextPadding);

        ann.BoxWidth = size.Width;
        ann.BoxHeight = size.Height;
    }

    private static void AutoSizeSpeechBubble(SpeechBubbleArrowAnnotation ann)
    {
        if (string.IsNullOrWhiteSpace(ann.Text))
            return;

        var size = MeasureTextBoxContent(
            ann.Text,
            ann.AnnotationFontSize,
            ann.FontFamily,
            Math.Max(160, ann.BoxWidth),
            Math.Max(56, ann.BoxHeight),
            CalloutTextPadding);

        ann.BoxWidth = size.Width;
        ann.BoxHeight = size.Height;
    }

    private static void AutoSizeRectangleText(RectangleAnnotation ann)
    {
        if (string.IsNullOrWhiteSpace(ann.Text))
            return;

        var currentWidth = ann.BoxWidth > 0 ? ann.BoxWidth : Math.Abs(ann.End.X - ann.Start.X);
        var currentHeight = ann.BoxHeight > 0 ? ann.BoxHeight : Math.Abs(ann.End.Y - ann.Start.Y);
        var size = MeasureTextBoxContent(
            ann.Text,
            ann.AnnotationFontSize,
            ann.FontFamily,
            Math.Max(80, currentWidth),
            Math.Max(34, currentHeight),
            RectangleTextPadding);

        var topLeft = new Point(Math.Min(ann.Start.X, ann.End.X), Math.Min(ann.Start.Y, ann.End.Y));
        ann.Start = topLeft;
        ann.BoxWidth = Math.Max(currentWidth, size.Width);
        ann.BoxHeight = Math.Max(currentHeight, size.Height);
        ann.End = new Point(ann.Start.X + ann.BoxWidth, ann.Start.Y + ann.BoxHeight);
    }

    private void InlineEditor_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && Keyboard.Modifiers != ModifierKeys.Shift)
        {
            CommitInlineEdit();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            CancelInlineEdit();
            e.Handled = true;
        }
    }

    private void CommitInlineEdit()
    {
        if (_activeInlineEditor == null || _editingAnnotation == null) return;

        var text = _activeInlineEditor.Text?.Trim() ?? "";
        var editorFontSize = _activeInlineEditor.FontSize;
        var editorFontFamily = _activeInlineEditor.FontFamily?.Source ?? "Segoe UI";
        _activeInlineEditor.TextChanged -= InlineEditor_TextChanged;
        _activeInlineEditor.KeyDown -= InlineEditor_KeyDown;
        AnnotationCanvas.Children.Remove(_activeInlineEditor);
        _activeInlineEditor = null;

        if (_editingAnnotation is TextAnnotation ta)
        {
            ta.Text = text;
            ta.AnnotationFontSize = editorFontSize;
            ta.FontFamily = editorFontFamily;
            AutoSizeTextAnnotation(ta);
        }
        else if (_editingAnnotation is SpeechBubbleArrowAnnotation sa)
        {
            sa.Text = text;
            sa.AnnotationFontSize = editorFontSize;
            sa.FontFamily = editorFontFamily;
            AutoSizeSpeechBubble(sa);
        }
        else if (_editingAnnotation is RectangleAnnotation ra)
        {
            ra.Text = text;
            ra.AnnotationFontSize = editorFontSize;
            ra.FontFamily = editorFontFamily;
            AutoSizeRectangleText(ra);
        }

        // Recreate the visual with the text
        if (_editingAnnotationIndex >= 0 && _editingAnnotationIndex < _annotations.Count)
        {
            ReplaceAnnotationVisual(_editingAnnotationIndex);
        }

        _editingAnnotation = null;
        _editingAnnotationIndex = -1;
    }

    private void CancelInlineEdit()
    {
        if (_activeInlineEditor == null) return;

        _activeInlineEditor.TextChanged -= InlineEditor_TextChanged;
        _activeInlineEditor.KeyDown -= InlineEditor_KeyDown;
        AnnotationCanvas.Children.Remove(_activeInlineEditor);
        _activeInlineEditor = null;

        // If the annotation was just created with empty text, remove it
        if (_editingAnnotation != null && _editingAnnotationIndex >= 0 && _editingAnnotationIndex < _annotations.Count)
        {
            var ann = _annotations[_editingAnnotationIndex];
            var isEmpty = ann switch
            {
                TextAnnotation t => string.IsNullOrWhiteSpace(t.Text),
                SpeechBubbleArrowAnnotation s => string.IsNullOrWhiteSpace(s.Text),
                RectangleAnnotation r => string.IsNullOrWhiteSpace(r.Text) && r.BoxWidth == 0, // Keep rectangle even if empty text? Yes.
                _ => false
            };
            
            // Only remove empty text/bubbles, NOT rectangles (rectangles are shapes first)
            if (ann is RectangleAnnotation) isEmpty = false;
            if (isEmpty)
            {
                AnnotationCanvas.Children.Remove(_annotationVisuals[_editingAnnotationIndex]);
                _annotationVisuals.RemoveAt(_editingAnnotationIndex);
                _annotations.RemoveAt(_editingAnnotationIndex);
            }
        }

        _editingAnnotation = null;
        _editingAnnotationIndex = -1;
    }

    #endregion

    #region Selection & Adorners

    private void SelectAnnotation(int index)
    {
        ClearSelection();
        _selectedIndex = index;
        _annotations[index].IsSelected = true;
        ShowSelectionAdorners(index);
    }

    private void ClearSelection()
    {
        if (_selectedIndex >= 0 && _selectedIndex < _annotations.Count)
            _annotations[_selectedIndex].IsSelected = false;
        _selectedIndex = -1;
        RemoveAdorners();
    }

    private void RemoveAdorners()
    {
        foreach (var a in _selectionAdorners)
            AnnotationCanvas.Children.Remove(a);
        _selectionAdorners.Clear();
    }

    private void ShowSelectionAdorners(int index)
    {
        RemoveAdorners();
        var ann = _annotations[index];
        var bounds = GetAnnotationBounds(ann);

        // Dashed selection rectangle
        var selRect = new System.Windows.Shapes.Rectangle
        {
            Width = bounds.Width + 8,
            Height = bounds.Height + 8,
            Stroke = new SolidColorBrush(Color.FromArgb(180, 255, 255, 255)),
            StrokeThickness = 1,
            StrokeDashArray = new DoubleCollection { 4, 2 },
            Fill = Brushes.Transparent
        };
        Canvas.SetLeft(selRect, bounds.X - 4);
        Canvas.SetTop(selRect, bounds.Y - 4);
        var center = GetAnnotationCenter(ann);
        if (Math.Abs(ann.RotationAngle) > 0.1)
        {
            selRect.RenderTransform = new RotateTransform(ann.RotationAngle, center.X - bounds.X + 4, center.Y - bounds.Y + 4);
        }
        AnnotationCanvas.Children.Add(selRect);
        _selectionAdorners.Add(selRect);

        // Rotation handle (circle above top-center)
        var topCenterX = bounds.X + bounds.Width / 2;
        var topCenterY = bounds.Y - 30;
        var topEdge = new Point(topCenterX, bounds.Y - 4);
        var handlePoint = new Point(topCenterX, topCenterY);

        if (Math.Abs(ann.RotationAngle) > 0.1)
        {
            topEdge = RotatePoint(topEdge, center, ann.RotationAngle);
            handlePoint = RotatePoint(handlePoint, center, ann.RotationAngle);
        }

        // Line from top-center of bounds to rotation handle
        var handleLine = new Line
        {
            X1 = topEdge.X, Y1 = topEdge.Y,
            X2 = handlePoint.X, Y2 = handlePoint.Y,
            Stroke = new SolidColorBrush(Color.FromArgb(150, 255, 255, 255)),
            StrokeThickness = 1
        };
        AnnotationCanvas.Children.Add(handleLine);
        _selectionAdorners.Add(handleLine);

        var rotCircle = new Ellipse
        {
            Width = 12, Height = 12,
            Fill = new SolidColorBrush(Color.FromArgb(200, 255, 255, 255)),
            Stroke = Brushes.Gray,
            StrokeThickness = 1,
            Cursor = Cursors.Hand
        };
        Canvas.SetLeft(rotCircle, handlePoint.X - 6);
        Canvas.SetTop(rotCircle, handlePoint.Y - 6);
        AnnotationCanvas.Children.Add(rotCircle);
        _selectionAdorners.Add(rotCircle);

        // Resize handles for text-bearing and box annotations
        if (ann is TextAnnotation || ann is SpeechBubbleArrowAnnotation || ann is RectangleAnnotation)
        {
            AddResizeHandle(RotatePoint(new Point(bounds.X - 4, bounds.Y - 4), center, ann.RotationAngle), "NW");
            AddResizeHandle(RotatePoint(new Point(bounds.Right + 4, bounds.Y - 4), center, ann.RotationAngle), "NE");
            AddResizeHandle(RotatePoint(new Point(bounds.X - 4, bounds.Bottom + 4), center, ann.RotationAngle), "SW");
            AddResizeHandle(RotatePoint(new Point(bounds.Right + 4, bounds.Bottom + 4), center, ann.RotationAngle), "SE");
        }
    }

    private void AddResizeHandle(Point center, string corner)
    {
        var handle = new System.Windows.Shapes.Rectangle
        {
            Width = 8, Height = 8,
            Fill = Brushes.White,
            Stroke = Brushes.Gray,
            StrokeThickness = 1,
            Cursor = corner is "NW" or "SE" ? Cursors.SizeNWSE : Cursors.SizeNESW,
            Tag = corner
        };
        Canvas.SetLeft(handle, center.X - 4);
        Canvas.SetTop(handle, center.Y - 4);
        AnnotationCanvas.Children.Add(handle);
        _selectionAdorners.Add(handle);
    }

    #endregion

    #region Hit Testing

    private bool HitTestRotationHandle(Point pos)
    {
        if (_selectedIndex < 0) return false;
        // Check the rotation circle adorner (last ellipse in adorners)
        foreach (var adorner in _selectionAdorners)
        {
            if (adorner is Ellipse circle && circle.Width == 12)
            {
                var cx = Canvas.GetLeft(circle) + 6;
                var cy = Canvas.GetTop(circle) + 6;
                if ((pos - new Point(cx, cy)).Length < 12)
                    return true;
            }
        }
        return false;
    }

    private string HitTestResizeHandles(Point pos)
    {
        foreach (var adorner in _selectionAdorners)
        {
            if (adorner is System.Windows.Shapes.Rectangle r && r.Tag is string corner && r.Width == 8)
            {
                var hx = Canvas.GetLeft(r) + 4;
                var hy = Canvas.GetTop(r) + 4;
                if ((pos - new Point(hx, hy)).Length < 10)
                    return corner;
            }
        }
        return "";
    }

    private int HitTestAnnotation(Point pos)
    {
        for (int i = _annotations.Count - 1; i >= 0; i--)
        {
            var ann = _annotations[i];
            var testPos = ToAnnotationSpace(pos, ann);
            var margin = 12.0;

            if (ann is TextAnnotation ta)
            {
                var r = new Rect(ta.Start.X, ta.Start.Y, ta.BoxWidth, ta.BoxHeight);
                r.Inflate(margin, margin);
                if (r.Contains(testPos)) return i;
            }
            else if (ann is RectangleAnnotation ra)
            {
                 var rx = Math.Min(ra.Start.X, ra.End.X);
                 var ry = Math.Min(ra.Start.Y, ra.End.Y);
                 var rw = ra.BoxWidth > 0 ? ra.BoxWidth : Math.Abs(ra.End.X - ra.Start.X);
                 var rh = ra.BoxHeight > 0 ? ra.BoxHeight : Math.Abs(ra.End.Y - ra.Start.Y);
                 var r = new Rect(rx, ry, rw, rh);
                 r.Inflate(margin, margin);
                 if (r.Contains(testPos)) return i;
            }
            else if (ann is SpeechBubbleArrowAnnotation sa)
            {
                var boxR = new Rect(sa.Start.X - sa.BoxWidth / 2, sa.Start.Y - sa.BoxHeight / 2, sa.BoxWidth, sa.BoxHeight);
                boxR.Inflate(margin, margin);
                if (boxR.Contains(testPos)) return i;
                if (PointToSegmentDistance(testPos, ann.Start, ann.End) < margin) return i;
            }
            else if (ann is CounterAnnotation)
            {
                if ((testPos - ann.Start).Length < CounterRadius + margin) return i;
            }
            else
            {
                if (PointToSegmentDistance(testPos, ann.Start, ann.End) < margin) return i;
                if ((testPos - ann.Start).Length < margin || (testPos - ann.End).Length < margin) return i;
            }
        }
        return -1;
    }

    private void Canvas_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        // The second click may have started a move before the double-click handler runs.
        AnnotationCanvas.ReleaseMouseCapture();
        _isMoving = false;
        _isDragging = false;
        _movingIndex = -1;

        var pos = e.GetPosition(AnnotationCanvas);
        var hitIndex = HitTestAnnotation(pos);
        if (hitIndex >= 0)
        {
             var ann = _annotations[hitIndex];
             // Enable re-editing for text-capable annotations
             if (ann is TextAnnotation || ann is SpeechBubbleArrowAnnotation || ann is RectangleAnnotation)
             {
                 _editingAnnotationIndex = hitIndex;
                 SelectAnnotation(hitIndex); // Select it too
                 
                 double fontSize = 16;
                 string text = "";
                 Color color = ann.AnnotationColor;
                 double w = 100, h = 50;

                 if (ann is TextAnnotation ta) { fontSize = ta.AnnotationFontSize; text = ta.Text; w = ta.BoxWidth; h = ta.BoxHeight; }
                 else if (ann is SpeechBubbleArrowAnnotation sa) { fontSize = sa.AnnotationFontSize; text = sa.Text; w = sa.BoxWidth; h = sa.BoxHeight; }
                 else if (ann is RectangleAnnotation ra) { fontSize = ra.AnnotationFontSize; text = ra.Text; w = ra.BoxWidth; h = ra.BoxHeight; }

                 // For rectangles/speech bubbles, calculate top-left of box
                 var startPos = ann.Start;
                 if (ann is SpeechBubbleArrowAnnotation sa2)
                     startPos = new Point(ann.Start.X - sa2.BoxWidth/2, ann.Start.Y - sa2.BoxHeight/2);
                 else if (ann is RectangleAnnotation ra2) 
                     startPos = new Point(Math.Min(ra2.Start.X, ra2.End.X), Math.Min(ra2.Start.Y, ra2.End.Y));

                 BeginInlineEdit(startPos, ann, w, h, fontSize, color);
                 if (_activeInlineEditor != null) 
                 {
                     _activeInlineEditor.Text = text;
                     _activeInlineEditor.SelectAll();
                     // Ensure focus again
                     _activeInlineEditor.Focus();
                 }
             }
        }
    }

    private static double PointToSegmentDistance(Point p, Point a, Point b)
    {
        var dx = b.X - a.X;
        var dy = b.Y - a.Y;
        var lenSq = dx * dx + dy * dy;
        if (lenSq == 0) return (p - a).Length;
        var t = Math.Clamp(((p.X - a.X) * dx + (p.Y - a.Y) * dy) / lenSq, 0, 1);
        var proj = new Point(a.X + t * dx, a.Y + t * dy);
        return (p - proj).Length;
    }

    #endregion

    #region Move

    private void MoveAnnotation(int index, Point mousePos)
    {
        RemoveAdorners();
        var ann = _annotations[index];
        var dx = mousePos.X - _moveOffset.X - ann.Start.X;
        var dy = mousePos.Y - _moveOffset.Y - ann.Start.Y;

        var visual = _annotationVisuals[index];
        TranslateTransform translate;

        if (visual.RenderTransform is TransformGroup group)
        {
            translate = group.Children.OfType<TranslateTransform>().FirstOrDefault()!;
            if (translate == null)
            {
                translate = new TranslateTransform();
                group.Children.Add(translate);
            }
        }
        else if (visual.RenderTransform is TranslateTransform existing)
        {
            translate = existing;
        }
        else
        {
            translate = new TranslateTransform();
            visual.RenderTransform = translate;
        }

        translate.X = dx;
        translate.Y = dy;
    }

    #endregion

    #region Resize

    private void StartResize(Point pos, string corner)
    {
        _isResizing = true;
        _resizingIndex = _selectedIndex;
        _resizeCorner = corner;

        var ann = _annotations[_selectedIndex];
        _resizeTransformCenter = GetAnnotationCenter(ann);
        _resizeTransformAngle = ann.RotationAngle;
        _resizeStart = ToAnnotationSpace(pos, _resizeTransformCenter, _resizeTransformAngle);
        if (ann is TextAnnotation ta) { _resizeOrigW = ta.BoxWidth; _resizeOrigH = ta.BoxHeight; _resizeOrigStart = ta.Start; }
        else if (ann is SpeechBubbleArrowAnnotation sa) { _resizeOrigW = sa.BoxWidth; _resizeOrigH = sa.BoxHeight; _resizeOrigStart = sa.Start; }
        else if (ann is RectangleAnnotation ra)
        {
            _resizeOrigW = ra.BoxWidth > 0 ? ra.BoxWidth : Math.Abs(ra.End.X - ra.Start.X);
            _resizeOrigH = ra.BoxHeight > 0 ? ra.BoxHeight : Math.Abs(ra.End.Y - ra.Start.Y);
            _resizeOrigStart = new Point(Math.Min(ra.Start.X, ra.End.X), Math.Min(ra.Start.Y, ra.End.Y));
        }

        RemoveAdorners();
        ResetVisualRefreshThrottle();
        AnnotationCanvas.CaptureMouse();
    }

    private void UpdateResize(Point pos, bool force = false)
    {
        var modelPos = ToAnnotationSpace(pos, _resizeTransformCenter, _resizeTransformAngle);
        var dx = modelPos.X - _resizeStart.X;
        var dy = modelPos.Y - _resizeStart.Y;
        var ann = _annotations[_resizingIndex];

        double newW = _resizeOrigW, newH = _resizeOrigH;
        var newStart = _resizeOrigStart;

        if (_resizeCorner.Contains('E')) newW = Math.Max(60, _resizeOrigW + dx);
        if (_resizeCorner.Contains('W')) { newW = Math.Max(60, _resizeOrigW - dx); newStart = new Point(_resizeOrigStart.X + (_resizeOrigW - newW), newStart.Y); }
        if (_resizeCorner.Contains('S')) newH = Math.Max(30, _resizeOrigH + dy);
        if (_resizeCorner.Contains('N')) { newH = Math.Max(30, _resizeOrigH - dy); newStart = new Point(newStart.X, _resizeOrigStart.Y + (_resizeOrigH - newH)); }

        if (ann is TextAnnotation ta)
        {
            ta.BoxWidth = newW; ta.BoxHeight = newH; ta.Start = newStart;
        }
        else if (ann is SpeechBubbleArrowAnnotation sa)
        {
            // SpeechBubble uses Start as center of box - just resize, keep Start fixed
            sa.BoxWidth = Math.Max(60, _resizeOrigW + (_resizeCorner.Contains('E') ? dx : _resizeCorner.Contains('W') ? -dx : 0));
            sa.BoxHeight = Math.Max(30, _resizeOrigH + (_resizeCorner.Contains('S') ? dy : _resizeCorner.Contains('N') ? -dy : 0));
        }
        else if (ann is RectangleAnnotation ra)
        {
            ra.BoxWidth = newW; ra.BoxHeight = newH;
            ra.Start = newStart;
            ra.End = new Point(newStart.X + newW, newStart.Y + newH);
        }

        if (ShouldSkipVisualRefresh(force))
            return;

        ReplaceAnnotationVisual(_resizingIndex);
    }

    #endregion

    #region Rotation

    private void StartRotation(Point pos)
    {
        _isRotating = true;
        _rotatingIndex = _selectedIndex;
        var ann = _annotations[_selectedIndex];
        _rotationCenter = GetAnnotationCenter(ann);
        _rotationStartAngle = Math.Atan2(pos.Y - _rotationCenter.Y, pos.X - _rotationCenter.X);
        RemoveAdorners();
        ResetVisualRefreshThrottle();
        AnnotationCanvas.CaptureMouse();
    }

    private void UpdateRotation(Point pos, bool force = false)
    {
        var currentAngle = Math.Atan2(pos.Y - _rotationCenter.Y, pos.X - _rotationCenter.X);
        var deltaDeg = (currentAngle - _rotationStartAngle) * 180.0 / Math.PI;
        _rotationStartAngle = currentAngle;

        var ann = _annotations[_rotatingIndex];
        ann.RotationAngle += deltaDeg;

        if (ShouldSkipVisualRefresh(force))
            return;

        _annotationVisuals[_rotatingIndex].RenderTransform = CreateAnnotationTransform(ann);
    }

    #endregion

    #region Visual Creation

    private static Line CreateAnnotationLine(Point start, Point end, Brush brush, double thickness)
    {
        return new Line
        {
            X1 = start.X,
            Y1 = start.Y,
            X2 = end.X,
            Y2 = end.Y,
            Stroke = brush,
            StrokeThickness = thickness,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            SnapsToDevicePixels = false
        };
    }

    private void AddArrowGeometry(Canvas canvas, Point start, Point end, Color color)
    {
        canvas.Children.Add(CreateAnnotationLine(start, end, BrushFromColor(Colors.Black, 110), StrokeWidth + 3.0));
        canvas.Children.Add(CreateArrowHead(start, end, Colors.Black, ArrowHeadSize + 2.8, 95));
        canvas.Children.Add(CreateAnnotationLine(start, end, BrushFromColor(color), StrokeWidth));
        canvas.Children.Add(CreateArrowHead(start, end, color, ArrowHeadSize, 255));
    }

    private UIElement CreateArrowVisual(ArrowAnnotation ann)
    {
        var canvas = new Canvas();
        AddArrowGeometry(canvas, ann.Start, ann.End, ann.AnnotationColor);
        return canvas;
    }

    private UIElement CreateRectangleVisual(RectangleAnnotation ann)
    {
        var x = Math.Min(ann.Start.X, ann.End.X);
        var y = Math.Min(ann.Start.Y, ann.End.Y);
        var w = Math.Abs(ann.End.X - ann.Start.X);
        var h = Math.Abs(ann.End.Y - ann.Start.Y);

        if (ann.BoxWidth > 0 && ann.BoxHeight > 0)
        {
            w = ann.BoxWidth;
            h = ann.BoxHeight;
        }

        var border = new Border
        {
            Width = w,
            Height = h,
            BorderBrush = BrushFromColor(ann.AnnotationColor),
            BorderThickness = new Thickness(StrokeWidth),
            Background = string.IsNullOrWhiteSpace(ann.Text)
                ? Brushes.Transparent
                : BrushFromColor(ann.AnnotationColor, 28),
            SnapsToDevicePixels = false,
            Child = new TextBlock
            {
                Text = ann.Text,
                Foreground = BrushFromColor(ann.AnnotationColor),
                FontSize = ann.AnnotationFontSize,
                FontFamily = SafeFontFamily(ann.FontFamily),
                FontWeight = FontWeights.SemiBold,
                TextWrapping = TextWrapping.Wrap,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Center,
                TextAlignment = TextAlignment.Center,
                Padding = RectangleTextPadding
            }
        };
        if (border.Child is TextBlock rectangleText)
            ApplyTextMetrics(rectangleText, ann.AnnotationFontSize);

        Canvas.SetLeft(border, x);
        Canvas.SetTop(border, y);
        return border;
    }

    private UIElement CreateSpeechBubbleVisual(SpeechBubbleArrowAnnotation ann)
    {
        var canvas = new Canvas();
        var brush = BrushFromColor(ann.AnnotationColor);

        // Box at Start (tail)
        var boxX = ann.Start.X - ann.BoxWidth / 2;
        var boxY = ann.Start.Y - ann.BoxHeight / 2;

        var border = new Border
        {
            Width = ann.BoxWidth,
            Height = ann.BoxHeight,
            Background = new SolidColorBrush(Color.FromArgb(220, 18, 18, 18)),
            BorderBrush = brush,
            BorderThickness = new Thickness(2),
            CornerRadius = new CornerRadius(5),
            SnapsToDevicePixels = false,
            Child = new TextBlock
            {
                Text = ann.Text,
                Foreground = Brushes.White,
                FontSize = ann.AnnotationFontSize,
                FontFamily = SafeFontFamily(ann.FontFamily),
                FontWeight = FontWeights.SemiBold,
                TextWrapping = TextWrapping.Wrap,
                Padding = CalloutTextPadding,
                VerticalAlignment = VerticalAlignment.Center,
                TextAlignment = TextAlignment.Left
            }
        };
        if (border.Child is TextBlock calloutText)
            ApplyTextMetrics(calloutText, ann.AnnotationFontSize);
        Canvas.SetLeft(border, boxX);
        Canvas.SetTop(border, boxY);
        canvas.Children.Add(border);

        // Arrow from box edge to End
        var edgePoint = ComputeBoxEdgeIntersection(ann.Start, ann.End, ann.BoxWidth, ann.BoxHeight);
        AddArrowGeometry(canvas, edgePoint, ann.End, ann.AnnotationColor);

        return canvas;
    }

    private static Point ComputeBoxEdgeIntersection(Point center, Point target, double w, double h)
    {
        var dx = target.X - center.X;
        var dy = target.Y - center.Y;
        if (Math.Abs(dx) < 0.1 && Math.Abs(dy) < 0.1)
            return new Point(center.X, center.Y - h / 2);

        var halfW = w / 2;
        var halfH = h / 2;

        // Check intersection with each edge
        double t = double.MaxValue;
        if (Math.Abs(dx) > 0.01)
        {
            var tx = (dx > 0 ? halfW : -halfW) / dx;
            if (tx > 0 && Math.Abs(dy * tx) <= halfH) t = Math.Min(t, tx);
        }
        if (Math.Abs(dy) > 0.01)
        {
            var ty = (dy > 0 ? halfH : -halfH) / dy;
            if (ty > 0 && Math.Abs(dx * ty) <= halfW) t = Math.Min(t, ty);
        }

        if (t == double.MaxValue) t = 0;
        return new Point(center.X + dx * t, center.Y + dy * t);
    }

    private UIElement CreateNumberedArrowVisual(NumberedArrowAnnotation ann)
    {
        var canvas = new Canvas();

        AddArrowGeometry(canvas, ann.Start, ann.End, ann.AnnotationColor);
        canvas.Children.Add(CreateNumberCircle(ann.Start, ann.Number, ann.AnnotationColor, ann.FontFamily));

        return canvas;
    }

    private UIElement CreateCounterVisual(CounterAnnotation ann)
    {
        return CreateNumberCircle(ann.Start, ann.Number, ann.AnnotationColor, ann.FontFamily);
    }

    private UIElement CreateNumberCircle(Point center, int number, Color color, string fontFamily = "Segoe UI")
    {
        var digitCount = Math.Max(1, Math.Abs(number).ToString(CultureInfo.InvariantCulture).Length);
        var fontSize = digitCount switch
        {
            1 => CounterRadius,
            2 => CounterRadius * 0.85,
            _ => CounterRadius * 0.68
        };

        var grid = new Grid
        {
            Width = CounterRadius * 2,
            Height = CounterRadius * 2,
            SnapsToDevicePixels = false
        };
        ApplySharpTextRendering(grid);
        grid.Children.Add(new Ellipse
        {
            Width = CounterRadius * 2, Height = CounterRadius * 2,
            Fill = BrushFromColor(color),
            Stroke = BrushFromColor(Colors.Black, 120),
            StrokeThickness = 1.5
        });
        grid.Children.Add(new TextBlock
        {
            Text = number.ToString(CultureInfo.InvariantCulture),
            Foreground = ContrastBrush(color),
            FontSize = fontSize,
            FontWeight = FontWeights.Bold,
            FontFamily = SafeFontFamily(fontFamily),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        });
        Canvas.SetLeft(grid, center.X - CounterRadius);
        Canvas.SetTop(grid, center.Y - CounterRadius);
        return grid;
    }

    private UIElement CreateTextVisual(TextAnnotation ann)
    {
        var border = new Border
        {
            Width = ann.BoxWidth,
            Height = ann.BoxHeight,
            Background = new SolidColorBrush(Color.FromArgb(220, 18, 18, 18)),
            BorderBrush = BrushFromColor(ann.AnnotationColor),
            BorderThickness = new Thickness(2),
            CornerRadius = new CornerRadius(4),
            SnapsToDevicePixels = false,
            Child = new TextBlock
            {
                Text = ann.Text,
                Foreground = new SolidColorBrush(ann.AnnotationColor),
                FontSize = ann.AnnotationFontSize,
                FontFamily = SafeFontFamily(ann.FontFamily),
                FontWeight = FontWeights.SemiBold,
                TextWrapping = TextWrapping.Wrap,
                Padding = TextPadding,
                VerticalAlignment = VerticalAlignment.Center,
                TextAlignment = TextAlignment.Left
            }
        };
        if (border.Child is TextBlock labelText)
            ApplyTextMetrics(labelText, ann.AnnotationFontSize);

        Canvas.SetLeft(border, ann.Start.X);
        Canvas.SetTop(border, ann.Start.Y);
        return border;
    }

    private Polygon CreateArrowHead(Point from, Point to, Color color, double size = ArrowHeadSize, byte alpha = 255)
    {
        var angle = Math.Atan2(to.Y - from.Y, to.X - from.X);
        var sin = Math.Sin(angle);
        var cos = Math.Cos(angle);

        return new Polygon
        {
            Points = new PointCollection
            {
                to,
                new Point(to.X - size * cos + size * 0.42 * sin,
                           to.Y - size * sin - size * 0.42 * cos),
                new Point(to.X - size * cos - size * 0.42 * sin,
                           to.Y - size * sin + size * 0.42 * cos)
            },
            Fill = BrushFromColor(color, alpha),
            SnapsToDevicePixels = false
        };
    }

    private UIElement RecreateVisual(AnnotationBase ann)
    {
        return ann switch
        {
            ArrowAnnotation a => CreateArrowVisual(a),
            RectangleAnnotation r => CreateRectangleVisual(r),
            SpeechBubbleArrowAnnotation s => CreateSpeechBubbleVisual(s),
            NumberedArrowAnnotation n => CreateNumberedArrowVisual(n),
            TextAnnotation t => CreateTextVisual(t),
            CounterAnnotation c => CreateCounterVisual(c),
            _ => new Canvas()
        };
    }

    #endregion

    #region Undo

    private void UndoBtn_Click(object sender, RoutedEventArgs e) => Undo();

    private void RefreshNextNumbers()
    {
        _counterNext = _annotations.OfType<CounterAnnotation>()
            .Select(a => a.Number)
            .DefaultIfEmpty(0)
            .Max() + 1;

        _numberArrowNext = _annotations.OfType<NumberedArrowAnnotation>()
            .Select(a => a.Number)
            .DefaultIfEmpty(0)
            .Max() + 1;
    }

    private void Undo()
    {
        // If inline editor is open, commit it first so the annotation is finalized
        if (_activeInlineEditor != null)
            CommitInlineEdit();

        if (_annotations.Count == 0) return;

        var lastIndex = _annotations.Count - 1;

        // Clear selection if it points to the annotation being removed
        if (_selectedIndex == lastIndex)
            ClearSelection();

        AnnotationCanvas.Children.Remove(_annotationVisuals[lastIndex]);
        _annotationVisuals.RemoveAt(lastIndex);
        _annotations.RemoveAt(lastIndex);
        RefreshNextNumbers();
    }

    #endregion

    #region Render & Copy

    private BitmapSource RenderAnnotatedImage()
    {
        CommitInlineEdit();
        ClearSelection();

        var width = (int)AnnotationCanvas.Width;
        var height = (int)AnnotationCanvas.Height;

        AnnotationCanvas.Measure(new Size(width, height));
        AnnotationCanvas.Arrange(new Rect(0, 0, width, height));
        AnnotationCanvas.UpdateLayout();

        var rtb = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(AnnotationCanvas);
        rtb.Freeze();
        return rtb;
    }

    private void CopyBtn_Click(object sender, RoutedEventArgs e)
    {
        var annotated = RenderAnnotatedImage();
        ClipboardHelper.CopyToClipboard(annotated);
        try
        {
            ClipboardHelper.SaveToPng(annotated, _filePath);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Copied to clipboard, but saving failed:\n{ex.Message}",
                "ChartSnap", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void CloseBtn_Click(object sender, RoutedEventArgs e) => Close();

    #endregion

    #region Preview helpers

    private void UpdateSpeechBubbleArrowTip(Point pos, bool force = false)
    {
        if (_arrowTipDragIndex < 0 || _arrowTipDragIndex >= _annotations.Count)
            return;

        var ann = _annotations[_arrowTipDragIndex];
        if (ann is not SpeechBubbleArrowAnnotation speechBubble)
            return;

        speechBubble.End = ToAnnotationSpace(pos, ann);

        if (ShouldSkipVisualRefresh(force))
            return;

        RemoveAdorners();
        ReplaceAnnotationVisual(_arrowTipDragIndex);
    }

    private void UpdateDragPreview(Point pos, bool force = false)
    {
        if (ShouldSkipVisualRefresh(force))
            return;

        RemovePreview();

        _previewVisual = _currentTool switch
        {
            AnnotationTool.Arrow => CreateArrowVisual(new ArrowAnnotation
            {
                Start = _dragStart,
                End = pos,
                AnnotationColor = _currentAnnotationColor,
                FontFamily = _currentFontFamily
            }),
            AnnotationTool.Rectangle => CreateRectangleVisual(new RectangleAnnotation
            {
                Start = _dragStart,
                End = pos,
                AnnotationColor = _currentAnnotationColor,
                AnnotationFontSize = _currentFontSize,
                FontFamily = _currentFontFamily
            }),
            AnnotationTool.SpeechBubbleArrow => CreateSpeechBubbleVisual(new SpeechBubbleArrowAnnotation
            {
                Start = _dragStart,
                End = pos,
                AnnotationColor = _currentAnnotationColor,
                AnnotationFontSize = _currentFontSize,
                Text = "",
                FontFamily = _currentFontFamily
            }),
            AnnotationTool.NumberedArrow => CreateNumberedArrowVisual(new NumberedArrowAnnotation
            {
                Start = _dragStart,
                End = pos,
                AnnotationColor = _currentAnnotationColor,
                Number = _numberArrowNext,
                FontFamily = _currentFontFamily
            }),
            _ => null
        };

        if (_previewVisual != null)
            AnnotationCanvas.Children.Add(_previewVisual);
    }

    private void RemovePreview()
    {
        if (_previewVisual != null)
        {
            AnnotationCanvas.Children.Remove(_previewVisual);
            _previewVisual = null;
        }
    }

    #endregion

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        // If inline editor is active, let it handle keys
        if (_activeInlineEditor != null) return;

        if (e.Key == Key.Escape)
        {
            if (_activeInlineEditor != null)
            {
                CancelInlineEdit();
                e.Handled = true;
                return;
            }
            if (_selectedIndex >= 0)
            {
                ClearSelection();
                e.Handled = true;
                return;
            }
            if (_currentTool != AnnotationTool.Pointer)
            {
                SetToolToPointer();
                e.Handled = true;
                return;
            }
            
            // Only close if no other state is active
            Close();
        }

        if (e.Key == Key.Z && Keyboard.Modifiers == ModifierKeys.Control)
        {
            Undo();
            e.Handled = true;
        }

        // Delete selected annotation
        if (e.Key == Key.Delete && _selectedIndex >= 0)
        {
            var idx = _selectedIndex;
            ClearSelection();
            AnnotationCanvas.Children.Remove(_annotationVisuals[idx]);
            _annotationVisuals.RemoveAt(idx);
            _annotations.RemoveAt(idx);
            RefreshNextNumbers();

            // Keep _selectedIndex in bounds after removal
            if (_selectedIndex >= _annotations.Count)
                _selectedIndex = -1;

            e.Handled = true;
        }
    }
}
