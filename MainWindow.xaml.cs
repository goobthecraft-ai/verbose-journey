using Microsoft.Win32;
using System.Collections.ObjectModel;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Ink;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace GalactorianStylus;

public sealed class ArtLayer
{
    public override string ToString() => Name;
    public string Name { get; set; } = "Layer";
    public double Opacity { get; set; } = 1;
    public InkCanvas Canvas { get; set; } = new() { Background = Brushes.Transparent, EditingMode = InkCanvasEditingMode.Ink };
}

public sealed class ProjectData
{
    public int Version { get; set; } = 1;
    public string Background { get; set; } = "#FFFFFFFF";
    public string? BackgroundImage { get; set; }
    public List<LayerData> Layers { get; set; } = new();
}
public sealed class LayerData
{
    public string Name { get; set; } = "Layer";
    public double Opacity { get; set; } = 1;
    public string Strokes { get; set; } = "";
}

public partial class MainWindow : Window
{
    private readonly ObservableCollection<ArtLayer> _layers = new();
    private readonly Stack<string> _undo = new();
    private readonly Stack<string> _redo = new();
    private bool _loading;
    private string? _currentFile;
    private string _backgroundHex = "#FFFFFFFF";
    private string? _pendingStrokeSnapshot;

    private ArtLayer? SelectedLayer => LayerList.SelectedItem as ArtLayer;

    public MainWindow()
    {
        InitializeComponent();
        LayerList.ItemsSource = _layers;
        AddLayer("Layer 1");
        UpdateBrush();
        UpdateStatus("Ready · New artwork");
    }

    private void AddLayer(string name)
    {
        var layer = new ArtLayer { Name = name };
        layer.Canvas.PreviewMouseDown += (_, _) => CapturePendingHistory();
        layer.Canvas.PreviewStylusDown += (_, _) => CapturePendingHistory();
        layer.Canvas.PreviewTouchDown += (_, _) => CapturePendingHistory();
        layer.Canvas.PreviewMouseUp += (_, _) => CommitPendingHistory();
        layer.Canvas.PreviewStylusUp += (_, _) => CommitPendingHistory();
        layer.Canvas.PreviewTouchUp += (_, _) => CommitPendingHistory();
        _layers.Add(layer);
        LayerHost.Children.Add(layer.Canvas);
        LayerList.SelectedItem = layer;
        RefreshLayerOrder();
    }

    private void RefreshLayerOrder()
    {
        LayerHost.Children.Clear();
        foreach (var layer in _layers) LayerHost.Children.Add(layer.Canvas);
        foreach (var layer in _layers) layer.Canvas.IsHitTestVisible = ReferenceEquals(layer, SelectedLayer);
        if (SelectedLayer != null) OpacitySlider.Value = SelectedLayer.Opacity;
    }

    private Color SelectedColor()
    {
        if (ColorPicker.SelectedItem is ComboBoxItem item && item.Tag is string hex)
            return (Color)ColorConverter.ConvertFromString(hex);
        return Colors.Black;
    }

    private void UpdateBrush()
    {
        if (SelectedLayer == null) return;
        SelectedLayer.Canvas.DefaultDrawingAttributes = new DrawingAttributes
        {
            Color = SelectedColor(), Width = SizeSlider.Value, Height = SizeSlider.Value,
            FitToCurve = true, IgnorePressure = false,
            IsHighlighter = HighlighterCheck.IsChecked == true
        };
    }

    private void Brush_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedLayer == null) return;
        SelectedLayer.Canvas.EditingMode = InkCanvasEditingMode.Ink;
        UpdateBrush(); UpdateStatus("Brush tool selected");
    }
    private void Eraser_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedLayer == null) return;
        SelectedLayer.Canvas.EditingMode = InkCanvasEditingMode.EraseByStroke;
        UpdateStatus("Stroke eraser selected");
    }
    private void BrushOptions_Changed(object sender, RoutedEventArgs e) => UpdateBrush();
    private void SizeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (SizeLabel != null) SizeLabel.Text = $"{SizeSlider.Value:0} px";
        UpdateBrush();
    }
    private void ColorPicker_SelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateBrush();

    private void LayerList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (LayerHost == null) return;
        RefreshLayerOrder(); UpdateBrush();
    }
    private void AddLayer_Click(object sender, RoutedEventArgs e)
    {
        RecordHistory(); AddLayer($"Layer {_layers.Count + 1}"); UpdateStatus("Layer added");
    }
    private void DeleteLayer_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedLayer == null || _layers.Count <= 1) { UpdateStatus("A document must contain at least one layer"); return; }
        RecordHistory();
        var index = _layers.IndexOf(SelectedLayer);
        LayerHost.Children.Remove(SelectedLayer.Canvas); _layers.Remove(SelectedLayer);
        LayerList.SelectedIndex = Math.Max(0, index - 1); UpdateStatus("Layer deleted");
    }
    private void MoveLayerUp_Click(object sender, RoutedEventArgs e) => MoveLayer(1);
    private void MoveLayerDown_Click(object sender, RoutedEventArgs e) => MoveLayer(-1);
    private void MoveLayer(int direction)
    {
        if (SelectedLayer == null) return;
        int index = _layers.IndexOf(SelectedLayer), target = index + direction;
        if (target < 0 || target >= _layers.Count) return;
        RecordHistory();
        var layer = SelectedLayer; _layers.RemoveAt(index); _layers.Insert(target, layer);
        LayerList.SelectedItem = layer; RefreshLayerOrder();
    }
    private void OpacitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (SelectedLayer == null || OpacitySlider == null) return;
        SelectedLayer.Opacity = OpacitySlider.Value; SelectedLayer.Canvas.Opacity = OpacitySlider.Value;
    }

    private void BackgroundPicker_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (BackgroundPicker.SelectedItem is ComboBoxItem item && item.Tag is string hex)
        {
            _backgroundHex = hex;
            if (Artboard != null) Artboard.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        }
    }

    private void CapturePendingHistory()
    {
        if (!_loading && _pendingStrokeSnapshot == null) _pendingStrokeSnapshot = SerializeProject();
    }
    private void CommitPendingHistory()
    {
        if (_loading || _pendingStrokeSnapshot == null) return;
        var before = _pendingStrokeSnapshot;
        _pendingStrokeSnapshot = null;
        if (before != SerializeProject()) { _undo.Push(before); _redo.Clear(); }
    }
    private void RecordHistory()
    {
        if (_loading) return;
        _undo.Push(SerializeProject()); _redo.Clear();
        if (_undo.Count > 60) { var keep = _undo.Reverse().Take(60).Reverse().ToArray(); _undo.Clear(); foreach (var s in keep) _undo.Push(s); }
    }
    private void Undo_Click(object sender, RoutedEventArgs e)
    {
        if (_undo.Count == 0) { UpdateStatus("Nothing to undo"); return; }
        _redo.Push(SerializeProject()); RestoreProject(_undo.Pop()); UpdateStatus("Undo");
    }
    private void Redo_Click(object sender, RoutedEventArgs e)
    {
        if (_redo.Count == 0) { UpdateStatus("Nothing to redo"); return; }
        _undo.Push(SerializeProject()); RestoreProject(_redo.Pop()); UpdateStatus("Redo");
    }
    private void Clear_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedLayer == null || SelectedLayer.Canvas.Strokes.Count == 0) return;
        if (MessageBox.Show("Clear the selected layer?", "Galactorian Stylus", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        RecordHistory(); SelectedLayer.Canvas.Strokes.Clear(); UpdateStatus("Selected layer cleared");
    }

    private string SerializeProject()
    {
        var data = new ProjectData { Background = _backgroundHex };
        if (BackgroundImage.Source is BitmapSource bitmap)
        {
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var ms = new MemoryStream(); encoder.Save(ms); data.BackgroundImage = Convert.ToBase64String(ms.ToArray());
        }
        foreach (var layer in _layers)
        {
            using var ms = new MemoryStream(); layer.Canvas.Strokes.Save(ms);
            data.Layers.Add(new LayerData { Name = layer.Name, Opacity = layer.Opacity, Strokes = Convert.ToBase64String(ms.ToArray()) });
        }
        return JsonSerializer.Serialize(data);
    }
    private void RestoreProject(string json)
    {
        var data = JsonSerializer.Deserialize<ProjectData>(json) ?? throw new InvalidDataException("Invalid project file");
        _loading = true;
        try
        {
            _layers.Clear(); LayerHost.Children.Clear();
            _backgroundHex = data.Background;
            Artboard.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(data.Background));
            BackgroundPicker.SelectedIndex = data.Background switch { "#00000000" => 1, "#FFE7E7EB" => 2, "#FF24242C" => 3, _ => 0 };
            BackgroundImage.Source = null;
            if (!string.IsNullOrWhiteSpace(data.BackgroundImage))
            {
                var bytes = Convert.FromBase64String(data.BackgroundImage);
                using var ms = new MemoryStream(bytes); var bmp = new BitmapImage(); bmp.BeginInit(); bmp.CacheOption = BitmapCacheOption.OnLoad; bmp.StreamSource = ms; bmp.EndInit(); bmp.Freeze(); BackgroundImage.Source = bmp;
            }
            foreach (var ld in data.Layers)
            {
                var layer = new ArtLayer { Name = ld.Name, Opacity = ld.Opacity };
                if (!string.IsNullOrEmpty(ld.Strokes))
                {
                    using var ms = new MemoryStream(Convert.FromBase64String(ld.Strokes));
                    layer.Canvas.Strokes = new StrokeCollection(ms);
                }
                layer.Canvas.Opacity = ld.Opacity;
                layer.Canvas.PreviewMouseDown += (_, _) => CapturePendingHistory();
        layer.Canvas.PreviewStylusDown += (_, _) => CapturePendingHistory();
        layer.Canvas.PreviewTouchDown += (_, _) => CapturePendingHistory();
        layer.Canvas.PreviewMouseUp += (_, _) => CommitPendingHistory();
        layer.Canvas.PreviewStylusUp += (_, _) => CommitPendingHistory();
        layer.Canvas.PreviewTouchUp += (_, _) => CommitPendingHistory();
                _layers.Add(layer); LayerHost.Children.Add(layer.Canvas);
            }
            if (_layers.Count == 0) AddLayer("Layer 1");
            LayerList.SelectedIndex = _layers.Count - 1; RefreshLayerOrder(); UpdateBrush();
        }
        finally { _loading = false; }
    }

    private void New_Click(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show("Start a new document? Unsaved changes will be lost.", "New document", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        _loading = true; try { _layers.Clear(); LayerHost.Children.Clear(); BackgroundImage.Source = null; _backgroundHex = "#FFFFFFFF"; Artboard.Background = Brushes.White; BackgroundPicker.SelectedIndex = 0; } finally { _loading = false; }
        AddLayer("Layer 1"); _undo.Clear(); _redo.Clear(); _currentFile = null; UpdateStatus("New document");
    }
    private void Open_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Filter = "Galactorian project (*.gstylus)|*.gstylus|PNG image (*.png)|*.png|JPEG image (*.jpg;*.jpeg)|*.jpg;*.jpeg" };
        if (dlg.ShowDialog(this) != true) return;
        try
        {
            if (Path.GetExtension(dlg.FileName).Equals(".gstylus", StringComparison.OrdinalIgnoreCase))
            { RestoreProject(File.ReadAllText(dlg.FileName)); _currentFile = dlg.FileName; }
            else
            {
                var bmp = new BitmapImage(); bmp.BeginInit(); bmp.CacheOption = BitmapCacheOption.OnLoad; bmp.UriSource = new Uri(dlg.FileName); bmp.EndInit(); bmp.Freeze();
                BackgroundImage.Source = bmp; UpdateStatus("Image opened as document background");
            }
            _undo.Clear(); _redo.Clear(); UpdateStatus($"Opened {Path.GetFileName(dlg.FileName)}");
        }
        catch (Exception ex) { MessageBox.Show($"Could not open file:\n{ex.Message}", "Galactorian Stylus", MessageBoxButton.OK, MessageBoxImage.Error); }
    }
    private void Save_Click(object sender, RoutedEventArgs e) { if (_currentFile == null) SaveAs_Click(sender, e); else SaveTo(_currentFile); }
    private void SaveAs_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new SaveFileDialog { Filter = "Galactorian project (*.gstylus)|*.gstylus", FileName = "Artwork.gstylus" };
        if (dlg.ShowDialog(this) == true) { _currentFile = dlg.FileName; SaveTo(_currentFile); }
    }
    private void SaveTo(string path)
    {
        try { File.WriteAllText(path, SerializeProject()); UpdateStatus($"Saved {Path.GetFileName(path)}"); }
        catch (Exception ex) { MessageBox.Show($"Could not save project:\n{ex.Message}", "Galactorian Stylus", MessageBoxButton.OK, MessageBoxImage.Error); }
    }
    private void ImportImage_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Filter = "Images|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif" };
        if (dlg.ShowDialog(this) != true) return;
        try
        {
            var bmp = new BitmapImage(); bmp.BeginInit(); bmp.CacheOption = BitmapCacheOption.OnLoad; bmp.UriSource = new Uri(dlg.FileName); bmp.EndInit(); bmp.Freeze();
            RecordHistory(); BackgroundImage.Source = bmp; UpdateStatus($"Imported {Path.GetFileName(dlg.FileName)} as background image");
        }
        catch (Exception ex) { MessageBox.Show(ex.Message, "Import image", MessageBoxButton.OK, MessageBoxImage.Error); }
    }
    private void Export_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new SaveFileDialog { Filter = "PNG image (*.png)|*.png", FileName = "Artwork.png" };
        if (dlg.ShowDialog(this) != true) return;
        try
        {
            var width = (int)Artboard.Width; var height = (int)Artboard.Height;
            var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            Artboard.Measure(new Size(width, height)); Artboard.Arrange(new Rect(0, 0, width, height)); bitmap.Render(Artboard);
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var stream = File.Create(dlg.FileName); encoder.Save(stream); UpdateStatus($"Exported {Path.GetFileName(dlg.FileName)}");
        }
        catch (Exception ex) { MessageBox.Show($"Export failed:\n{ex.Message}", "Export PNG", MessageBoxButton.OK, MessageBoxImage.Error); }
    }
    private void UpdateStatus(string text) => StatusText.Text = text;
}
