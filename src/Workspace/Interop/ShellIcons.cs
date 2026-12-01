using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Workspace.Interop;

/// <summary>
/// Gets the same icon Windows shows in Start/Explorer for a shell path: an exe, a file,
/// or "shell:AppsFolder\&lt;AppID&gt;" (works for packaged apps like Teams, Outlook, Claude, Settings).
/// </summary>
internal static class ShellIcons
{
    private const int SiigbfBiggerSizeOk = 0x1;
    private const int SiigbfIconOnly = 0x4;
    private static readonly Guid IidImageFactory = new("bcc18b79-ba16-442f-80c4-8a59c30c463b");

    /// <summary>
    /// Recolors an icon to one hue while keeping its shading: each pixel's luminance picks a shade of
    /// <paramref name="tint"/> (darker parts stay dimmer), alpha is preserved. Detail survives, color doesn't.
    /// </summary>
    public static BitmapSource Tint(BitmapSource source, Color tint)
    {
        var bgra = source.Format == PixelFormats.Pbgra32 ? source : new FormatConvertedBitmap(source, PixelFormats.Pbgra32, null, 0);
        int w = bgra.PixelWidth, h = bgra.PixelHeight, stride = w * 4;
        var px = new byte[stride * h];
        bgra.CopyPixels(px, stride, 0);

        for (var i = 0; i < px.Length; i += 4)
        {
            var a = px[i + 3];
            if (a == 0) continue;
            // Unpremultiply, take perceived luminance, map to 45–100% of the tint.
            double b = px[i] * 255.0 / a, g = px[i + 1] * 255.0 / a, r = px[i + 2] * 255.0 / a;
            var lum = (0.2126 * r + 0.7152 * g + 0.0722 * b) / 255.0;
            var k = 0.45 + 0.55 * lum;
            px[i] = (byte)Math.Round(tint.B * k * a / 255.0);
            px[i + 1] = (byte)Math.Round(tint.G * k * a / 255.0);
            px[i + 2] = (byte)Math.Round(tint.R * k * a / 255.0);
        }

        var result = BitmapSource.Create(w, h, 96, 96, PixelFormats.Pbgra32, null, px, stride);
        result.Freeze();
        return result;
    }

    public static ImageSource? TryGet(string? shellPath, Color tint, int size = 32) =>
        TryGet(shellPath, size) is BitmapSource icon ? Tint(icon, tint) : null;

    public static ImageSource? TryGet(string? shellPath, int size = 32)
    {
        if (string.IsNullOrWhiteSpace(shellPath)) return null;
        if (!shellPath.StartsWith("shell:", StringComparison.OrdinalIgnoreCase) && !File.Exists(shellPath)) return null;

        try
        {
            SHCreateItemFromParsingName(shellPath, IntPtr.Zero, IidImageFactory, out var factory);
            try
            {
                if (factory.GetImage(new NativeSize { Cx = size, Cy = size }, SiigbfIconOnly | SiigbfBiggerSizeOk, out var hbitmap) != 0)
                    return null;
                try
                {
                    var image = ToBitmapSource(hbitmap);
                    image.Freeze();
                    return image;
                }
                finally
                {
                    DeleteObject(hbitmap);
                }
            }
            finally
            {
                Marshal.ReleaseComObject(factory);
            }
        }
        catch (Exception ex) when (ex is COMException or ArgumentException or FileNotFoundException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// Copies the 32-bit premultiplied DIB directly so the alpha channel survives
    /// (CreateBitmapSourceFromHBitmap tends to drop it), flipping bottom-up DIBs.
    /// </summary>
    private static BitmapSource ToBitmapSource(IntPtr hbitmap)
    {
        var dib = new DibSection();
        var got = GetObject(hbitmap, Marshal.SizeOf<DibSection>(), ref dib);
        if (got == 0 || dib.BmBitsPixel != 32 || dib.BmBits == IntPtr.Zero)
            return Imaging.CreateBitmapSourceFromHBitmap(hbitmap, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());

        var width = dib.BmWidth;
        var height = dib.BmHeight;
        var stride = dib.BmWidthBytes;
        var pixels = new byte[stride * height];
        Marshal.Copy(dib.BmBits, pixels, 0, pixels.Length);

        if (dib.BiHeight > 0) // bottom-up: flip rows
        {
            var row = new byte[stride];
            for (int top = 0, bottom = height - 1; top < bottom; top++, bottom--)
            {
                Buffer.BlockCopy(pixels, top * stride, row, 0, stride);
                Buffer.BlockCopy(pixels, bottom * stride, pixels, top * stride, stride);
                Buffer.BlockCopy(row, 0, pixels, bottom * stride, stride);
            }
        }

        return BitmapSource.Create(width, height, 96, 96, PixelFormats.Pbgra32, null, pixels, stride);
    }

    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItemImageFactory
    {
        [PreserveSig]
        int GetImage(NativeSize size, int flags, out IntPtr phbm);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeSize
    {
        public int Cx;
        public int Cy;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DibSection
    {
        // BITMAP
        public int BmType;
        public int BmWidth;
        public int BmHeight;
        public int BmWidthBytes;
        public ushort BmPlanes;
        public ushort BmBitsPixel;
        public IntPtr BmBits;
        // BITMAPINFOHEADER
        public uint BiSize;
        public int BiWidth;
        public int BiHeight;
        public ushort BiPlanes;
        public ushort BiBitCount;
        public uint BiCompression;
        public uint BiSizeImage;
        public int BiXPelsPerMeter;
        public int BiYPelsPerMeter;
        public uint BiClrUsed;
        public uint BiClrImportant;
        // dsBitfields[3], dshSection, dsOffset
        public uint Bitfield0;
        public uint Bitfield1;
        public uint Bitfield2;
        public IntPtr DshSection;
        public uint DsOffset;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
    private static extern void SHCreateItemFromParsingName(string path, IntPtr pbc,
        [MarshalAs(UnmanagedType.LPStruct)] Guid riid, out IShellItemImageFactory factory);

    [DllImport("gdi32.dll")]
    private static extern int GetObject(IntPtr hgdiobj, int cbBuffer, ref DibSection obj);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr hObject);
}
