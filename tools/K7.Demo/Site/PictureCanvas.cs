using System.Text;
using Microsoft.Playwright;

namespace K7.Demo.Site;

/// <summary>Crops, resizes and writes JPEG files, with the canvas of the browser.</summary>
internal sealed class PictureCanvas : IAsyncDisposable
{
    private const string Script = """
        async ([source, x, y, width, height, pageWidth, outputWidth, outputHeight, quality]) => {
          const image = new Image();
          image.src = source;
          await image.decode();
          const scale = image.width / (pageWidth || width);
          const canvas = document.createElement('canvas');
          canvas.width = outputWidth;
          canvas.height = outputHeight;
          const context = canvas.getContext('2d');
          context.imageSmoothingQuality = 'high';
          context.drawImage(image, x * scale, y * scale,
            pageWidth ? width * scale : image.width, pageWidth ? height * scale : image.height, 0, 0, outputWidth, outputHeight);
          return canvas.toDataURL('image/jpeg', quality).split(',')[1];
        }
        """;

    private readonly IPage _page;

    private PictureCanvas(IPage page)
    {
        _page = page;
    }

    public static async Task<PictureCanvas> OpenAsync(IBrowser browser) => new(await browser.NewPageAsync());

    public async ValueTask DisposeAsync() => await _page.CloseAsync();

    public Task CropAsync(byte[] png, Crop crop, int pageWidth, float quality, string file) =>
        WriteAsync($"data:image/png;base64,{Convert.ToBase64String(png)}", crop, pageWidth, quality, file);

    public Task DrawAsync(string svg, int width, int height, string file) =>
        WriteAsync($"data:image/svg+xml;base64,{Convert.ToBase64String(Encoding.UTF8.GetBytes(svg))}", new Crop(0, 0, width, height, width), 0, 0.85f, file);

    private async Task WriteAsync(string source, Crop crop, int pageWidth, float quality, string file)
    {
        var outputHeight = (int)Math.Round(crop.Height * (double)crop.OutputWidth / crop.Width);
        var data = await _page.EvaluateAsync<string>(Script, new object[]
        {
            source, crop.X, crop.Y, crop.Width, crop.Height, pageWidth, crop.OutputWidth, outputHeight, quality
        });
        await File.WriteAllBytesAsync(file, Convert.FromBase64String(data));
    }
}
