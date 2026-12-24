using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace AudionSystemManager.Views;

internal static class ProductMarks
{
    static readonly Dictionary<string, Bitmap> Bitmaps = new();

    public static Image Icon(string id)
    {
        if (!Bitmaps.TryGetValue(id, out var bitmap))
        {
            using var stream = AssetLoader.Open(new Uri($"avares://AudionSystemManager/Assets/ProductMarks/{id}.png"));
            bitmap = new Bitmap(stream);
            Bitmaps[id] = bitmap;
        }

        const double size = 20;
        var image = new Image { Source = bitmap, Width = size, Height = size, IsHitTestVisible = false };
        RenderOptions.SetBitmapInterpolationMode(image, BitmapInterpolationMode.HighQuality);
        PixelGrid.Marker(image, size);
        return image;
    }
}
