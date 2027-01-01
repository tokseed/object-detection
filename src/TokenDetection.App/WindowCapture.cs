using System.Runtime.InteropServices;
using System.Windows.Interop;
using OpenCvSharp;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;
using WinRT;

namespace TokenDetection.App;

internal static class WindowCapture
{
    private const DirectXPixelFormat Format = DirectXPixelFormat.B8G8R8A8UIntNormalized;

    public static async Task RunAsync(System.Windows.Window owner, int intervalMs, Func<Mat, Task> analyze, CancellationToken token)
    {
        if (!GraphicsCaptureSession.IsSupported())
            throw new InvalidOperationException("Windows Graphics Capture недоступен.");

        var picker = new GraphicsCapturePicker();
        AttachPicker(picker, new WindowInteropHelper(owner).Handle);
        var item = await picker.PickSingleItemAsync();
        if (item is null)
            throw new OperationCanceledException("Источник не выбран.");
        token.ThrowIfCancellationRequested();

        using var device = CreateDevice();
        var size = item.Size;
        using var pool = Direct3D11CaptureFramePool.CreateFreeThreaded(device, Format, 2, size);
        using var session = pool.CreateCaptureSession(item);
        session.IsCursorCaptureEnabled = false;
        using var sourceClosed = CancellationTokenSource.CreateLinkedTokenSource(token);
        void OnClosed(GraphicsCaptureItem sender, object args) => sourceClosed.Cancel();
        item.Closed += OnClosed;
        try
        {
            session.StartCapture();
            await Task.Run(async () =>
            {
                var lastFrame = System.Diagnostics.Stopwatch.StartNew();
                while (true)
                {
                    await Task.Delay(intervalMs, sourceClosed.Token);
                    using var frame = pool.TryGetNextFrame();
                    if (frame is null)
                    {
                        if (lastFrame.Elapsed > TimeSpan.FromSeconds(5))
                            throw new InvalidOperationException("Источник перестал передавать кадры.");
                        continue;
                    }
                    lastFrame.Restart();
                    var actual = frame.ContentSize;
                    if (actual.Width != size.Width || actual.Height != size.Height)
                    {
                        frame.Dispose();
                        if (actual.Width > 0 && actual.Height > 0)
                        {
                            size = actual;
                            pool.Recreate(device, Format, 2, size);
                        }
                        continue;
                    }

                    using var bitmap = await SoftwareBitmap.CreateCopyFromSurfaceAsync(frame.Surface);
                    var length = checked(bitmap.PixelWidth * bitmap.PixelHeight * 4);
                    var buffer = new Windows.Storage.Streams.Buffer((uint)length);
                    bitmap.CopyToBuffer(buffer);
                    using var reader = DataReader.FromBuffer(buffer);
                    var pixels = new byte[length];
                    reader.ReadBytes(pixels);
                    using var bgra = new Mat(bitmap.PixelHeight, bitmap.PixelWidth, MatType.CV_8UC4);
                    Marshal.Copy(pixels, 0, bgra.Data, length);
                    using var crop = new Mat(bgra, new Rect(0, 0, size.Width, size.Height));
                    using var bgr = new Mat();
                    Cv2.CvtColor(crop, bgr, ColorConversionCodes.BGRA2BGR);
                    await analyze(bgr);
                }
            }, sourceClosed.Token);
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            throw new InvalidOperationException("Окно захвата закрыто.");
        }
        finally
        {
            item.Closed -= OnClosed;
        }
    }

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int InitializePicker(nint instance, nint window);

    private static void AttachPicker(GraphicsCapturePicker picker, nint window)
    {
        var iid = new Guid("3e68d4bd-7135-4d10-8018-9fb6d9f33fa1");
        var native = ((IWinRTObject)picker).NativeObject.ThisPtr;
        Marshal.ThrowExceptionForHR(Marshal.QueryInterface(native, in iid, out var interop));
        try
        {
            var method = Marshal.ReadIntPtr(Marshal.ReadIntPtr(interop), 3 * IntPtr.Size);
            var initialize = Marshal.GetDelegateForFunctionPointer<InitializePicker>(method);
            Marshal.ThrowExceptionForHR(initialize(interop, window));
        }
        finally { Marshal.Release(interop); }
    }

    private static IDirect3DDevice CreateDevice()
    {
        Marshal.ThrowExceptionForHR(D3D11CreateDevice(0, 1, 0, 0x20, 0, 0, 7,
            out var device, 0, 0));
        try
        {
            var iid = new Guid("54ec77fa-1377-44e6-8c32-88fd5f44c84c");
            Marshal.ThrowExceptionForHR(Marshal.QueryInterface(device, in iid, out var dxgi));
            try
            {
                Marshal.ThrowExceptionForHR(CreateDirect3D11DeviceFromDXGIDevice(dxgi, out var inspectable));
                try { return MarshalInterface<IDirect3DDevice>.FromAbi(inspectable); }
                finally { Marshal.Release(inspectable); }
            }
            finally { Marshal.Release(dxgi); }
        }
        finally { Marshal.Release(device); }
    }

    [DllImport("d3d11.dll", ExactSpelling = true)]
    private static extern int D3D11CreateDevice(nint adapter, int driverType, nint software, uint flags,
        nint levels, uint levelCount, uint sdkVersion, out nint device, nint featureLevel, nint context);

    [DllImport("d3d11.dll", ExactSpelling = true)]
    private static extern int CreateDirect3D11DeviceFromDXGIDevice(nint device, out nint inspectable);
}
