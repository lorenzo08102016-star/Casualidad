using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace Casualidad;

public sealed class AdrenalineGaugeService
{
    // The "Poussée d'adrénaline" percentage is the right-hand gauge in the
    // small pair of gauges near the bottom-center of the Seafight map.
    // We intentionally keep the capture box to the RIGHT of the neighbouring
    // 100% gauge so that only this gauge is OCR-scanned.
    // Coordinates calibrated against the user's Seafight screenshot (full game window).
    // The adrenaline gauge is the RIGHT tile of the two small gauges near the bottom.
    private const double RegionLeft = 0.625;
    private const double RegionTop = 0.80;
    private const double RegionWidth = 0.060;
    private const double RegionHeight = 0.090;

    // Center of the 100% adrenaline tile, relative to the Seafight window.
    // MainWindow uses these with the same foreground + physical-click routine as "Jouer".
    public const double ActivationX = 0.637;
    public const double ActivationY = 0.850;

    private readonly OcrEngine? _ocrEngine;
    private int _lastPercentage = -1;
    private bool _readyRaised;

    public AdrenalineGaugeService()
    {
        _ocrEngine = OcrEngine.TryCreateFromUserProfileLanguages();
    }

    public bool IsAvailable => _ocrEngine is not null;

    public int LastPercentage => _lastPercentage;

    public async Task<int?> ReadPercentageAsync(IntPtr mapHandle, CancellationToken cancellationToken = default)
    {
        if (_ocrEngine is null)
            return null;

        if (!GetWindowRectangle(mapHandle, out Rectangle window))
            return null;

        int left = window.Left + (int)Math.Round(window.Width * RegionLeft);
        int top = window.Top + (int)Math.Round(window.Height * RegionTop);
        int width = Math.Max(70, (int)Math.Round(window.Width * RegionWidth));
        int height = Math.Max(50, (int)Math.Round(window.Height * RegionHeight));

        // Stay inside the map window.
        width = Math.Min(width, window.Right - left);
        height = Math.Min(height, window.Bottom - top);
        if (width <= 0 || height <= 0)
            return null;

        using Bitmap capture = new(width, height, PixelFormat.Format32bppArgb);
        using (Graphics graphics = Graphics.FromImage(capture))
        {
            graphics.CopyFromScreen(left, top, 0, 0, capture.Size, CopyPixelOperation.SourceCopy);
        }

        cancellationToken.ThrowIfCancellationRequested();

        int? percentage = null;

        // The gauge text is tiny. Try several enlarged/contrasted versions
        // instead of relying on one raw OCR pass.
        foreach (Bitmap variant in BuildOcrVariants(capture))
        {
            using (variant)
            {
                byte[] png = EncodePng(variant);
                using var stream = new InMemoryRandomAccessStream();
                using var writer = new DataWriter(stream);

                writer.WriteBytes(png);
                await writer.StoreAsync();
                await writer.FlushAsync();
                stream.Seek(0);

                BitmapDecoder decoder = await BitmapDecoder.CreateAsync(stream);
                using SoftwareBitmap bitmap = await decoder.GetSoftwareBitmapAsync(
                    BitmapPixelFormat.Bgra8,
                    BitmapAlphaMode.Premultiplied);

                OcrResult result = await _ocrEngine.RecognizeAsync(bitmap);
                percentage = ParsePercentage(result.Text);

                if (percentage.HasValue)
                    break;
            }

            cancellationToken.ThrowIfCancellationRequested();
        }

        if (percentage.HasValue)
        {
            _lastPercentage = percentage.Value;

            if (percentage.Value < 100)
                _readyRaised = false;
        }

        return percentage;
    }

    public bool IsReadyToActivate => _lastPercentage >= 100 && !_readyRaised;

    public bool ConsumeReached100()
    {
        if (!IsReadyToActivate)
            return false;

        _readyRaised = true;
        return true;
    }

    public bool TryActivate(IntPtr mapHandle)
    {
        if (!IsReadyToActivate || !GetWindowRectangle(mapHandle, out Rectangle window))
            return false;

        int x = Math.Clamp((int)Math.Round(window.Width * ActivationX), 0, window.Width - 1);
        int y = Math.Clamp((int)Math.Round(window.Height * ActivationY), 0, window.Height - 1);
        IntPtr lParam = (IntPtr)((y << 16) | (x & 0xFFFF));

        PostMessage(mapHandle, WM_MOUSEMOVE, IntPtr.Zero, lParam);
        PostMessage(mapHandle, WM_LBUTTONDOWN, (IntPtr)MK_LBUTTON, lParam);
        PostMessage(mapHandle, WM_LBUTTONUP, IntPtr.Zero, lParam);

        _readyRaised = true;
        return true;
    }

    private static int? ParsePercentage(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;

        string normalized = text
            .Replace("\r", " ")
            .Replace("\n", " ")
            .Replace(",", ".")
            .Trim();

        MatchCollection matches = Regex.Matches(
            normalized,
            @"(?<!\d)(?:100(?:\.0+)?)\s*%");

        foreach (Match match in matches)
        {
            if (double.TryParse(
                    match.Value.Replace("%", "").Trim(),
                    System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture,
                    out double value))
            {
                return Math.Clamp((int)Math.Round(value), 0, 100);
            }
        }

        // Windows OCR occasionally drops the % symbol. The capture box is
        // deliberately restricted to the adrenaline gauge, so a standalone
        // value from 0..100 is still useful here.
        Match number = Regex.Match(normalized, @"(?<!\d)(100)(?!\d)");
        if (number.Success)
            return 100;

        Match anyNumber = Regex.Match(normalized, @"(?<!\d)(\d{1,3})(?:\.\d+)?\s*%?");
        if (anyNumber.Success &&
            int.TryParse(anyNumber.Groups[1].Value, out int parsed) &&
            parsed >= 0 && parsed <= 100)
            return parsed;

        return null;
    }

    private static IEnumerable<Bitmap> BuildOcrVariants(Bitmap source)
    {
        using Bitmap enlarged = new(source.Width * 4, source.Height * 4, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(enlarged))
        {
            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
            g.DrawImage(source, new Rectangle(0, 0, enlarged.Width, enlarged.Height));
        }

        yield return new Bitmap(enlarged);

        Bitmap grayscale = new(enlarged.Width, enlarged.Height, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(grayscale))
        {
            var matrix = new ColorMatrix(new[]
            {
                new[] { 0.30f, 0.30f, 0.30f, 0f, 0f },
                new[] { 0.59f, 0.59f, 0.59f, 0f, 0f },
                new[] { 0.11f, 0.11f, 0.11f, 0f, 0f },
                new[] { 0f, 0f, 0f, 1f, 0f },
                new[] { 0f, 0f, 0f, 0f, 1f }
            });
            using var attributes = new ImageAttributes();
            attributes.SetColorMatrix(matrix);
            g.DrawImage(enlarged,
                new Rectangle(0, 0, enlarged.Width, enlarged.Height),
                0, 0, enlarged.Width, enlarged.Height,
                GraphicsUnit.Pixel,
                attributes);
        }

        yield return grayscale;

        Bitmap threshold = new(grayscale.Width, grayscale.Height, PixelFormat.Format32bppArgb);
        for (int y = 0; y < grayscale.Height; y++)
        {
            for (int x = 0; x < grayscale.Width; x++)
            {
                Color color = grayscale.GetPixel(x, y);
                int value = (color.R + color.G + color.B) / 3;
                threshold.SetPixel(x, y, value >= 150 ? Color.White : Color.Black);
            }
        }

        yield return threshold;
    }

    private static byte[] EncodePng(Bitmap bitmap)
    {
        using var stream = new MemoryStream();
        bitmap.Save(stream, ImageFormat.Png);
        return stream.ToArray();
    }

    private static bool GetWindowRectangle(IntPtr hWnd, out Rectangle rectangle)
    {
        rectangle = default;
        if (hWnd == IntPtr.Zero)
            return false;

        if (!GetWindowRect(hWnd, out RECT rect))
            return false;

        rectangle = Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom);
        return rectangle.Width > 0 && rectangle.Height > 0;
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private readonly struct RECT
    {
        public readonly int Left;
        public readonly int Top;
        public readonly int Right;
        public readonly int Bottom;
    }

    private const uint WM_MOUSEMOVE = 0x0200;
    private const uint WM_LBUTTONDOWN = 0x0201;
    private const uint WM_LBUTTONUP = 0x0202;
    private const int MK_LBUTTON = 0x0001;

    [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
    private static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
}
