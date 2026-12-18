using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text.Json;
using Microsoft.Win32;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Ink;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace GalactorianStylus;

public sealed class ArtLayer
{
    public string Name { get; set; } = "Layer";
    public double Opacity { get; set; } = 1;

    public InkCanvas Canvas { get; } = new()
    {
        Background = Brushes.Transparent,
        EditingMode = InkCanvasEditingMode.Ink
    };

    public override string ToString() => Name;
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

    private ArtLayer? SelectedLayer => LayerList?.SelectedItem as ArtLayer;

    public MainWindow()
    {
        InitializeComponent();

        LayerList.ItemsSource = _layers;
        AddLayer("Layer 1");
        UpdateBrush();
        UpdateStatus("Ready · New artwork");
    }

    private void AttachLayerHistoryEvents(ArtLayer layer)
    {
        layer.Canvas.PreviewMouseDown += (_, _) => CapturePendingHistory();
        layer.Canvas.PreviewStylusDown += (_, _) => CapturePendingHistory();
        layer.Canvas.PreviewTouchDown += (_, _) => CapturePendingHistory();

        layer.Canvas.PreviewMouseUp += (_, _) => CommitPendingHistory();
        layer.Canvas.PreviewStylusUp += (_, _) => CommitPendingHistory();
        layer.Canvas.PreviewTouchUp += (_, _) => CommitPendingHistory();
    }

    private void AddLayer(string name)
    {
        var layer = new ArtLayer { Name = name };
        AttachLayerHistoryEvents(layer);

        _layers.Add(layer);
        LayerHost.Children.Add(layer.Canvas);
        LayerList.SelectedItem = layer;
        RefreshLayerOrder();
    }

    private void RefreshLayerOrder()
    {
        if (LayerHost == null)
            return;

        LayerHost.Children.Clear();

        foreach (var layer in _layers)
        {
            LayerHost.Children.Add(layer.Canvas);
            layer.Canvas.IsHitTestVisible = ReferenceEquals(layer, SelectedLayer);
        }

        if (SelectedLayer != null && OpacitySlider != null)
            OpacitySlider.Value = SelectedLayer.Opacity;
    }

    private Color SelectedColor()
    {
        if (ColorPicker?.SelectedItem is ComboBoxItem item &&
            item.Tag is string hex &&
            ColorConverter.ConvertFromString(hex) is Color color)
        {
            return color;
        }

        return Colors.Black;
    }

    private void UpdateBrush()
    {
        if (SelectedLayer == null || SizeSlider == null)
            return;

        var size = Math.Max(1, SizeSlider.Value);

        SelectedLayer.Canvas.DefaultDrawingAttributes = new DrawingAttributes
        {
            Color = SelectedColor(),
            Width = size,
            Height = size,
            FitToCurve = true,
            IgnorePressure = false,
            IsHighlighter = HighlighterCheck?.IsChecked == true
        };
    }

    private void Brush_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedLayer == null)
            return;

        SelectedLayer.Canvas.EditingMode = InkCanvasEditingMode.Ink;
        UpdateBrush();
        UpdateStatus("Brush tool selected");
    }

    private void Eraser_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedLayer == null)
            return;

        SelectedLayer.Canvas.EditingMode = InkCanvasEditingMode.EraseByStroke;
        UpdateStatus("Stroke eraser selected");
    }

    private void BrushOptions_Changed(object sender, RoutedEventArgs e) => UpdateBrush();

    private void SizeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (SizeLabel != null && SizeSlider != null)
            SizeLabel.Text = $"{SizeSlider.Value:0} px";

        UpdateBrush();
    }

    private void ColorPicker_SelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateBrush();

    private void LayerList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (LayerHost == null)
            return;

        RefreshLayerOrder();
        UpdateBrush();
    }

    private void AddLayer_Click(object sender, RoutedEventArgs e)
    {
        RecordHistory();
        AddLayer($"Layer {_layers.Count + 1}");
        UpdateStatus("Layer added");
    }

    private void DeleteLayer_Click(object sender, RoutedEventArgs e)
    {
        var layer = SelectedLayer;

        if (layer == null || _layers.Count <= 1)
        {
            UpdateStatus("A document must contain at least one layer");
            return;
        }

        RecordHistory();

        var index = _layers.IndexOf(layer);
        LayerHost.Children.Remove(layer.Canvas);
        _layers.Remove(layer);
        LayerList.SelectedIndex = Math.Max(0, index - 1);

        RefreshLayerOrder();
        UpdateStatus("Layer deleted");
    }

    private void MoveLayerUp_Click(object sender, RoutedEventArgs e) => MoveLayer(1);
    private void MoveLayerDown_Click(object sender, RoutedEventArgs e) => MoveLayer(-1);

    private void MoveLayer(int direction)
    {
        if (SelectedLayer == null)
            return;

        var index = _layers.IndexOf(SelectedLayer);
        var target = index + direction;

        if (target < 0 || target >= _layers.Count)
            return;

        RecordHistory();

        var layer = SelectedLayer;
        _layers.RemoveAt(index);
        _layers.Insert(target, layer);
        LayerList.SelectedItem = layer;

        RefreshLayerOrder();
    }

    private void OpacitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (SelectedLayer == null || OpacitySlider == null)
            return;

        SelectedLayer.Opacity = Math.Clamp(OpacitySlider.Value, 0, 1);
        SelectedLayer.Canvas.Opacity = SelectedLayer.Opacity;
    }

    private void BackgroundPicker_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || BackgroundPicker?.SelectedItem is not ComboBoxItem item ||
            item.Tag is not string hex)
        {
            return;
        }

        if (hex == _backgroundHex)
            return;

        RecordHistory();
        _backgroundHex = hex;

        if (Artboard != null && ColorConverter.ConvertFromString(hex) is Color color)
            Artboard.Background = new SolidColorBrush(color);
    }

    private void CapturePendingHistory()
    {
        if (!_loading && _pendingStrokeSnapshot == null)
            _pendingStrokeSnapshot = SerializeProject();
    }

    private void CommitPendingHistory()
    {
        if (_loading || _pendingStrokeSnapshot == null)
            return;

        var before = _pendingStrokeSnapshot;
        _pendingStrokeSnapshot = null;

        if (before != SerializeProject())
        {
            PushUndo(before);
            _redo.Clear();
        }
    }

    private void PushUndo(string snapshot)
    {
        _undo.Push(snapshot);

        if (_undo.Count <= 60)
            return;

        var keep = _undo.Reverse().Take(60).Reverse().ToArray();
        _undo.Clear();

        foreach (var item in keep)
            _undo.Push(item);
    }

    private void RecordHistory()
    {
        if (_loading)
            return;

        PushUndo(SerializeProject());
        _redo.Clear();
    }

    private void Undo_Click(object sender, RoutedEventArgs e)
    {
        if (_undo.Count == 0)
        {
            UpdateStatus("Nothing to undo");
            return;
        }

        _pendingStrokeSnapshot = null;
        _redo.Push(SerializeProject());
        RestoreProject(_undo.Pop());
        UpdateStatus("Undo");
    }

    private void Redo_Click(object sender, RoutedEventArgs e)
    {
        if (_redo.Count == 0)
        {
            UpdateStatus("Nothing to redo");
            return;
        }

        _pendingStrokeSnapshot = null;
        PushUndo(SerializeProject());
        RestoreProject(_redo.Pop());
        UpdateStatus("Redo");
    }

    private void Clear_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedLayer == null || SelectedLayer.Canvas.Strokes.Count == 0)
            return;

        if (MessageBox.Show(
                "Clear the selected layer?",
                "Galactorian Stylus",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question) != MessageBoxResult.Yes)
        {
            return;
        }

        RecordHistory();
        SelectedLayer.Canvas.Strokes.Clear();
        UpdateStatus("Selected layer cleared");
    }

    private string SerializeProject()
    {
        var data = new ProjectData { Background = _backgroundHex };

        if (BackgroundImage?.Source is BitmapSource bitmap)
        {
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));

            using var stream = new MemoryStream();
            encoder.Save(stream);
            data.BackgroundImage = Convert.ToBase64String(stream.ToArray());
        }

        foreach (var layer in _layers)
        {
            using var stream = new MemoryStream();
            layer.Canvas.Strokes.Save(stream);

            data.Layers.Add(new LayerData
            {
                Name = layer.Name,
                Opacity = layer.Opacity,
                Strokes = Convert.ToBase64String(stream.ToArray())
            });
        }

        return JsonSerializer.Serialize(data);
    }

    private void RestoreProject(string json)
    {
        var data = JsonSerializer.Deserialize<ProjectData>(json)
                   ?? throw new InvalidDataException("Invalid project file.");

        _loading = true;
        _pendingStrokeSnapshot = null;

        try
        {
            _layers.Clear();
            LayerHost.Children.Clear();

            _backgroundHex = string.IsNullOrWhiteSpace(data.Background)
                ? "#FFFFFFFF"
                : data.Background;

            if (ColorConverter.ConvertFromString(_backgroundHex) is not Color backgroundColor)
                throw new InvalidDataException("The project contains an invalid background color.");

            Artboard.Background = new SolidColorBrush(backgroundColor);

            BackgroundPicker.SelectedIndex = _backgroundHex switch
            {
                "#00000000" => 1,
                "#FFE7E7EB" => 2,
                "#FF24242C" => 3,
                _ => 0
            };

            BackgroundImage.Source = null;

            if (!string.IsNullOrWhiteSpace(data.BackgroundImage))
            {
                var bytes = Convert.FromBase64String(data.BackgroundImage);

                using var stream = new MemoryStream(bytes);
                var image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.StreamSource = stream;
                image.EndInit();
                image.Freeze();

                BackgroundImage.Source = image;
            }

            foreach (var layerData in data.Layers ?? new List<LayerData>())
            {
                var layer = new ArtLayer
                {
                    Name = string.IsNullOrWhiteSpace(layerData.Name) ? "Layer" : layerData.Name,
                    Opacity = Math.Clamp(layerData.Opacity, 0, 1)
                };

                if (!string.IsNullOrWhiteSpace(layerData.Strokes))
                {
                    var strokeBytes = Convert.FromBase64String(layerData.Strokes);
                    using var stream = new MemoryStream(strokeBytes);
                    layer.Canvas.Strokes = new StrokeCollection(stream);
                }

                layer.Canvas.Opacity = layer.Opacity;
                AttachLayerHistoryEvents(layer);

                _layers.Add(layer);
                LayerHost.Children.Add(layer.Canvas);
            }

            if (_layers.Count == 0)
                AddLayer("Layer 1");

            LayerList.SelectedIndex = _layers.Count - 1;
            RefreshLayerOrder();
            UpdateBrush();
        }
        finally
        {
            _loading = false;
        }
    }

    private void New_Click(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show(
                "Start a new document? Unsaved changes will be lost.",
                "New document",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning) != MessageBoxResult.Yes)
        {
            return;
        }

        _loading = true;

        try
        {
            _layers.Clear();
            LayerHost.Children.Clear();
            BackgroundImage.Source = null;
            _backgroundHex = "#FFFFFFFF";
            Artboard.Background = Brushes.White;
            BackgroundPicker.SelectedIndex = 0;
        }
        finally
        {
            _loading = false;
        }

        _pendingStrokeSnapshot = null;
        AddLayer("Layer 1");
        _undo.Clear();
        _redo.Clear();
        _currentFile = null;
        UpdateStatus("New document");
    }

    private void Open_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Filter = "Galactorian project (*.gstylus)|*.gstylus|PNG image (*.png)|*.png|JPEG image (*.jpg;*.jpeg)|*.jpg;*.jpeg"
        };

        if (dialog.ShowDialog(this) != true)
            return;

        try
        {
            var extension = Path.GetExtension(dialog.FileName);

            if (extension.Equals(".gstylus", StringComparison.OrdinalIgnoreCase))
            {
                RestoreProject(File.ReadAllText(dialog.FileName));
                _currentFile = dialog.FileName;
            }
            else
            {
                var image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.UriSource = new Uri(dialog.FileName);
                image.EndInit();
                image.Freeze();

                RecordHistory();
                BackgroundImage.Source = image;
                _currentFile = null;
                UpdateStatus("Image opened as document background");
            }

            _undo.Clear();
            _redo.Clear();
            UpdateStatus($"Opened {Path.GetFileName(dialog.FileName)}");
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"Could not open file:\n{ex.Message}",
                "Galactorian Stylus",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (_currentFile == null)
            SaveAs_Click(sender, e);
        else
            SaveTo(_currentFile);
    }

    private void SaveAs_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog
        {
            Filter = "Galactorian project (*.gstylus)|*.gstylus",
            FileName = "Artwork.gstylus"
        };

        if (dialog.ShowDialog(this) == true && SaveTo(dialog.FileName))
            _currentFile = dialog.FileName;
    }

    private bool SaveTo(string path)
    {
        try
        {
            File.WriteAllText(path, SerializeProject());
            UpdateStatus($"Saved {Path.GetFileName(path)}");
            return true;
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"Could not save project:\n{ex.Message}",
                "Galactorian Stylus",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            return false;
        }
    }

    private void ImportImage_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Filter = "Images|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif"
        };

        if (dialog.ShowDialog(this) != true)
            return;

        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.UriSource = new Uri(dialog.FileName);
            image.EndInit();
            image.Freeze();

            RecordHistory();
            BackgroundImage.Source = image;
            UpdateStatus($"Imported {Path.GetFileName(dialog.FileName)} as background image");
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Import image", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void Export_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog
        {
            Filter = "PNG image (*.png)|*.png",
            FileName = "Artwork.png"
        };

        if (dialog.ShowDialog(this) != true)
            return;

        try
        {
            UpdateLayout();

            var width = (int)Math.Ceiling(
                double.IsNaN(Artboard.Width) ? Artboard.ActualWidth : Artboard.Width);
            var height = (int)Math.Ceiling(
                double.IsNaN(Artboard.Height) ? Artboard.ActualHeight : Artboard.Height);

            if (width <= 0 || height <= 0)
                throw new InvalidOperationException("The artboard has no valid size to export.");

            var bitmap = new RenderTargetBitmap(
                width, height, 96, 96, PixelFormats.Pbgra32);

            Artboard.Measure(new Size(width, height));
            Artboard.Arrange(new Rect(0, 0, width, height));
            Artboard.UpdateLayout();
            bitmap.Render(Artboard);

            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));

            using var stream = File.Create(dialog.FileName);
            encoder.Save(stream);

            UpdateStatus($"Exported {Path.GetFileName(dialog.FileName)}");
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"Export failed:\n{ex.Message}",
                "Export PNG",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private void UpdateStatus(string text)
    {
        if (StatusText != null)
            StatusText.Text = text;
    }
}
