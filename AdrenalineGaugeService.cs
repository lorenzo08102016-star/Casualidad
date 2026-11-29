using System;
using System.Drawing;
using System.Drawing.Imaging;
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
    private const double RegionLeft = 0.680;
    private const double RegionTop = 0.835;
    private const double RegionWidth = 0.045;
    private const double RegionHeight = 0.065;

    // Center of the right-hand adrenaline button, relative to the map window.
    private const double ActivationX = 0.695;
    private const double ActivationY = 0.845;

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
        int width = Math.Max(40, (int)Math.Round(window.Width * RegionWidth));
        int height = Math.Max(30, (int)Math.Round(window.Height * RegionHeight));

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

        byte[] png = EncodePng(capture);
        using var stream = new InMemoryRandomAccessStream();
        using var writer = new DataWriter(stream);

        writer.WriteBytes(png);
        await writer.StoreAsync();
        await writer.FlushAsync();
        stream.Seek(0);

        cancellationToken.ThrowIfCancellationRequested();

        BitmapDecoder decoder = await BitmapDecoder.CreateAsync(stream);
        using SoftwareBitmap bitmap = await decoder.GetSoftwareBitmapAsync(
            BitmapPixelFormat.Bgra8,
            BitmapAlphaMode.Premultiplied);

        OcrResult result = await _ocrEngine.RecognizeAsync(bitmap);
        int? percentage = ParsePercentage(result.Text);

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
