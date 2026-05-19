using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Valve.VR;
using VRBeatrice.Core.Ui;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using MapFlags = Vortice.Direct3D11.MapFlags;
using Format = Vortice.DXGI.Format;

namespace VRBeatrice.WristOverlay.Gpu;

/// <summary>
/// Staging → single DEFAULT texture for OpenVR. Caller must <see cref="FlushGpu"/> after <c>SetOverlayTexture</c>
/// (OpenVR samples on the next compositor pass; flush-after-bind avoids one-frame lag on many drivers).
/// </summary>
internal sealed class OverlayD3D11Texture : IDisposable
{
    private readonly byte[] _rowScratch = new byte[OverlayUiRenderer.MainWidth * 4];

    private ID3D11Device? _device;
    private ID3D11DeviceContext? _context;
    private ID3D11Texture2D? _staging;
    private ID3D11Texture2D? _present;
    private int _width;
    private int _height;

    internal void EnsureCapacity(int width, int height)
    {
        if (_present is not null && _staging is not null && _width == width && _height == height)
            return;

        DisposeGpuTextures();

        if (_device is null || _context is null)
            CreateDevice();

        _width = width;
        _height = height;

        var sampleDesc = new SampleDescription(1, 0);

        var stagingDesc = new Texture2DDescription
        {
            Width = (uint)width,
            Height = (uint)height,
            MipLevels = 1,
            ArraySize = 1,
            Format = Format.B8G8R8A8_UNorm,
            SampleDescription = sampleDesc,
            Usage = ResourceUsage.Staging,
            CPUAccessFlags = CpuAccessFlags.Write,
        };

        var presentDesc = new Texture2DDescription
        {
            Width = (uint)width,
            Height = (uint)height,
            MipLevels = 1,
            ArraySize = 1,
            Format = Format.B8G8R8A8_UNorm,
            SampleDescription = sampleDesc,
            Usage = ResourceUsage.Default,
            BindFlags = BindFlags.ShaderResource,
            CPUAccessFlags = CpuAccessFlags.None,
        };

        _staging = _device!.CreateTexture2D(stagingDesc);
        _present = _device.CreateTexture2D(presentDesc);
    }

    internal void UploadFromBitmap(Bitmap bitmap)
    {
        if (_staging is null || _present is null || _context is null)
            throw new InvalidOperationException("GPU textures not allocated.");

        if (bitmap.PixelFormat != PixelFormat.Format32bppArgb)
            throw new ArgumentException("Expected Format32bppArgb bitmap.", nameof(bitmap));

        var rect = new Rectangle(0, 0, bitmap.Width, bitmap.Height);
        var data = bitmap.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            _context.Map(_staging, 0, MapMode.Write, MapFlags.None, out var mapped).CheckError();
            try
            {
                CopyRows(data, mapped, bitmap.Width, bitmap.Height);
            }
            finally
            {
                _context.Unmap(_staging, 0);
            }
        }
        finally
        {
            bitmap.UnlockBits(data);
        }

        _context.CopyResource(_present, _staging);
        // Flush before bind so the copy is complete; caller flushes again after SetOverlayTexture.
        _context.Flush();
    }

    internal Texture_t ToOpenVRTexture()
    {
        if (_present is null)
            throw new InvalidOperationException("GPU texture not allocated.");

        return new Texture_t
        {
            handle = _present.NativePointer,
            eType = ETextureType.DirectX,
            eColorSpace = EColorSpace.Auto,
        };
    }

    internal void FlushGpu() => _context?.Flush();

    private void CopyRows(BitmapData src, MappedSubresource mapped, int width, int height)
    {
        var rowBytes = width * 4;
        if (rowBytes > _rowScratch.Length)
            throw new InvalidOperationException("Bitmap wider than scratch buffer.");

        var scan0 = src.Scan0;
        var dstBase = mapped.DataPointer;
        var pitch = (int)mapped.RowPitch;

        for (var y = 0; y < height; y++)
        {
            Marshal.Copy(IntPtr.Add(scan0, y * src.Stride), _rowScratch, 0, rowBytes);
            Marshal.Copy(_rowScratch, 0, IntPtr.Add(dstBase, y * pitch), rowBytes);
        }
    }

    private void CreateDevice()
    {
        var levels = new[]
        {
            FeatureLevel.Level_11_1,
            FeatureLevel.Level_11_0,
        };

        if (TryCreateDevice(DriverType.Hardware, levels, out var dev, out var ctx))
        {
            _device = dev;
            _context = ctx;
            return;
        }

        if (TryCreateDevice(DriverType.Warp, levels, out dev, out ctx))
        {
            Console.WriteLine("VRBeatrice wrist overlay: using WARP for D3D11 texture uploads.");
            _device = dev;
            _context = ctx;
            return;
        }

        throw new InvalidOperationException("D3D11 device creation failed (hardware and WARP).");
    }

    private static bool TryCreateDevice(DriverType driver, FeatureLevel[] levels, out ID3D11Device device, out ID3D11DeviceContext context)
    {
        device = null!;
        context = null!;

        try
        {
            var flags = DeviceCreationFlags.BgraSupport;
            var result = D3D11.D3D11CreateDevice(
                null,
                driver,
                flags,
                levels,
                out device,
                out _,
                out context);

            result.CheckError();
            return true;
        }
        catch
        {
            device?.Dispose();
            context?.Dispose();
            device = null!;
            context = null!;
            return false;
        }
    }

    private void DisposeGpuTextures()
    {
        _staging?.Dispose();
        _staging = null;
        _present?.Dispose();
        _present = null;
        _width = 0;
        _height = 0;
    }

    public void Dispose()
    {
        DisposeGpuTextures();
        _context?.Dispose();
        _context = null;
        _device?.Dispose();
        _device = null;
    }
}
