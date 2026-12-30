namespace OverComplete.Menu;

// The published raster is only for the current frame. A slow image can finish
// after the selection changed; don't display it or enqueue work for every key.
internal sealed class Artwork(Theme theme, bool sixel)
{
    private sealed record Picture(Thumbnail Bitmap, string? SixelData);
    private (string Path, int Width, int Height)? _imageKey;
    private Task<Picture?>? _image;
    private string? _folderKey;
    private Task<(string Detail, string Contents)?>? _folder;
    private (int Width, int Height, Picture Picture)? _panorama;
    internal Task? Pending { get; private set; }
    internal Sixel? Graphic { get; private set; }
    internal string? Dimensions { get; private set; }

    public void BeginFrame()
    {
        Pending = null;
        Graphic = null;
        Dimensions = null;
    }

    public CompletionItem Folder(CompletionItem item)
    {
        if (item.DirectoryPath is not { } path) return item;
        if (_folderKey != path && _folder is not { IsCompleted: false })
        {
            _folderKey = path;
            _folder = Task.Run(() => FileValues.Describe(path));
        }
        if (_folderKey != path || _folder is { IsCompleted: false }) Pending = _folder;
        else if (_folder is { IsCompletedSuccessfully: true, Result: { } info })
            return item with { Description = info.Contents, Detail = info.Detail };
        return item;
    }

    private Picture Encode(Thumbnail bitmap) => new(bitmap, sixel ? Sixel.Encode(bitmap) : null);

    public string[] Paint(string? path, int x, int y, int width, int height)
    {
        Picture? art = null;
        int scale = sixel ? 10 : 1;
        if (path != null)
        {
            var key = (path, width, height);
            if (_imageKey != key && _image is not { IsCompleted: false })
            {
                _imageKey = key;
                _image = Task.Run(() =>
                {
                    var thumb = Thumbnail.Read(path, (sixel ? Math.Min(width, 24) : width) * scale, height * scale, theme.Details);
                    return thumb == null ? null : Encode(thumb);
                });
            }
            if (_imageKey != key || _image is { IsCompleted: false }) Pending = _image;
            else if (_image is { IsCompletedSuccessfully: true }) art = _image.Result;
        }
        if (art == null && theme.Art != Scene.None)
        {
            if (_panorama is not { } p || p.Width != width || p.Height != height)
                _panorama = (width, height, Encode(Panorama.Create(theme, width, height, scale)));
            art = _panorama.Value.Picture;
        }
        var lines = Enumerable.Repeat(new string(' ', width), height).ToArray();
        if (art != null)
        {
            Dimensions = art.Bitmap.Dimensions;
            int dy = (height - (art.Bitmap.Height + 2 * scale - 1) / (2 * scale)) / 2;
            if (art.SixelData != null)
                Graphic = new(x + (width - (art.Bitmap.Width + 9) / 10) / 2, y + dy, art.SixelData);
            else
                foreach (string line in art.Bitmap.Render(width, theme.Details)) lines[dy++] = line;
        }
        return lines;
    }
}
