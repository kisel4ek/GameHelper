#include <windows.graphics.capture.interop.h>
#include <windows.graphics.directx.direct3d11.interop.h>
#include <shellapi.h>
#include <windowsx.h>
#include <d3d11.h>
#include <d3dcompiler.h>
#include <dxgi1_2.h>
#include <dcomp.h>
#include <wrl.h>
#include <winrt/base.h>
#include <winrt/Windows.Foundation.h>
#include <winrt/Windows.Graphics.Capture.h>
#include <winrt/Windows.Graphics.DirectX.h>
#include <winrt/Windows.Graphics.DirectX.Direct3D11.h>
#include <mutex>
#include <string>
#include <vector>
#include <cstdlib>

#pragma comment(lib, "d3d11.lib")
#pragma comment(lib, "dxgi.lib")
#pragma comment(lib, "dcomp.lib")
#pragma comment(lib, "d3dcompiler.lib")
#pragma comment(lib, "runtimeobject.lib")
#pragma comment(lib, "user32.lib")
#pragma comment(lib, "shell32.lib")
#pragma comment(lib, "oleaut32.lib")
#pragma comment(lib, "windowsapp.lib")

using Microsoft::WRL::ComPtr;
using namespace winrt;
using namespace winrt::Windows::Graphics::Capture;
using namespace winrt::Windows::Graphics::DirectX;
using namespace winrt::Windows::Graphics::DirectX::Direct3D11;

namespace
{
    constexpr int kSourceWidth = 1440;
    constexpr int kSourceHeight = 1080;
    constexpr int kWmDisplayChange = 0x007e;
    constexpr int kWmQuit = 0x8001;

    HWND g_overlay = nullptr;
    HWND g_target = nullptr;
    HWND g_owner = nullptr;
    LONG_PTR g_oldStyle = 0;
    LONG_PTR g_oldExStyle = 0;
    RECT g_oldRect = {};
    bool g_hasSavedWindow = false;
    bool g_active = false;
    HANDLE g_stopEvent = nullptr;
    HANDLE g_readyEvent = nullptr;
    HANDLE g_stateEvent = nullptr;
    HANDLE g_toggleEvent = nullptr;
    HANDLE g_parentProcess = nullptr;
    HANDLE g_frameReady = nullptr;
    UINT g_monitorWidth = 0;
    UINT g_monitorHeight = 0;
    std::mutex g_frameMutex;
    ComPtr<ID3D11Device> g_device;
    ComPtr<ID3D11DeviceContext> g_context;
    ComPtr<IDXGISwapChain1> g_swapChain;
    ComPtr<ID3D11RenderTargetView> g_rtv;
    ComPtr<ID3D11VertexShader> g_vertexShader;
    ComPtr<ID3D11PixelShader> g_pixelShader;
    ComPtr<ID3D11SamplerState> g_sampler;
    ComPtr<ID3D11Texture2D> g_captureTexture;
    ComPtr<ID3D11ShaderResourceView> g_captureView;
    ComPtr<IDCompositionDevice> g_composition;
    ComPtr<IDCompositionTarget> g_compositionTarget;
    ComPtr<IDCompositionVisual> g_visual;
    Direct3D11CaptureFramePool g_framePool{ nullptr };
    GraphicsCaptureSession g_session{ nullptr };
    GraphicsCaptureItem g_captureItem{ nullptr };
    event_token g_frameToken{};
    event_token g_closedToken{};
    bool g_hasFrameToken = false;
    bool g_hasClosedToken = false;
    std::wstring g_error;

    RECT MonitorRectFor(HWND window)
    {
        HMONITOR monitor = MonitorFromWindow(window, MONITOR_DEFAULTTONEAREST);
        MONITORINFO info = {};
        info.cbSize = sizeof(info);
        if (monitor && GetMonitorInfoW(monitor, &info)) return info.rcMonitor;
        RECT rect = {};
        GetWindowRect(window, &rect);
        return rect;
    }

    void SaveWindowState()
    {
        if (g_hasSavedWindow) return;
        g_oldStyle = GetWindowLongPtrW(g_target, GWL_STYLE);
        g_oldExStyle = GetWindowLongPtrW(g_target, GWL_EXSTYLE);
        GetWindowRect(g_target, &g_oldRect);
        g_hasSavedWindow = true;
    }

    void RestoreWindowState()
    {
        if (!g_hasSavedWindow || !IsWindow(g_target)) return;
        SetWindowLongPtrW(g_target, GWL_STYLE, g_oldStyle);
        SetWindowLongPtrW(g_target, GWL_EXSTYLE, g_oldExStyle);
        SetWindowPos(g_target, nullptr,
            g_oldRect.left, g_oldRect.top,
            g_oldRect.right - g_oldRect.left,
            g_oldRect.bottom - g_oldRect.top,
            SWP_FRAMECHANGED | SWP_NOZORDER | SWP_NOACTIVATE | SWP_SHOWWINDOW);
        g_hasSavedWindow = false;
    }

    void SetError(const wchar_t* text)
    {
        g_error = text ? text : L"Неизвестная ошибка.";
    }

    HRESULT CreateShadersAndSampler()
    {
        static const char shader[] =
            "Texture2D frameTexture : register(t0);"
            "SamplerState frameSampler : register(s0);"
            "struct VOut { float4 position : SV_Position; float2 uv : TEXCOORD0; };"
            "VOut VSMain(uint id : SV_VertexID) {"
            "  VOut o; float2 p[3] = { float2(-1,-1), float2(-1,3), float2(3,-1) };"
            "  float2 u[3] = { float2(0,1), float2(0,-1), float2(2,1) };"
            "  o.position=float4(p[id],0,1); o.uv=u[id]; return o; }"
            "float4 PSMain(VOut i) : SV_Target { return frameTexture.Sample(frameSampler,i.uv); }";

        ComPtr<ID3DBlob> vs, ps, errors;
        HRESULT hr = D3DCompile(shader, sizeof(shader) - 1, nullptr, nullptr, nullptr,
            "VSMain", "vs_4_0", D3DCOMPILE_OPTIMIZATION_LEVEL3, 0, &vs, &errors);
        if (FAILED(hr)) return hr;
        hr = D3DCompile(shader, sizeof(shader) - 1, nullptr, nullptr, nullptr,
            "PSMain", "ps_4_0", D3DCOMPILE_OPTIMIZATION_LEVEL3, 0, &ps, &errors);
        if (FAILED(hr)) return hr;
        hr = g_device->CreateVertexShader(vs->GetBufferPointer(), vs->GetBufferSize(), nullptr, &g_vertexShader);
        if (FAILED(hr)) return hr;
        hr = g_device->CreatePixelShader(ps->GetBufferPointer(), ps->GetBufferSize(), nullptr, &g_pixelShader);
        if (FAILED(hr)) return hr;

        ComPtr<ID3D10Multithread> multithread;
        if (SUCCEEDED(g_device.As(&multithread))) multithread->SetMultithreadProtected(TRUE);

        D3D11_SAMPLER_DESC sampler = {};
        sampler.Filter = D3D11_FILTER_MIN_MAG_LINEAR_MIP_POINT;
        sampler.AddressU = D3D11_TEXTURE_ADDRESS_CLAMP;
        sampler.AddressV = D3D11_TEXTURE_ADDRESS_CLAMP;
        sampler.AddressW = D3D11_TEXTURE_ADDRESS_CLAMP;
        sampler.MinLOD = 0;
        sampler.MaxLOD = D3D11_FLOAT32_MAX;
        return g_device->CreateSamplerState(&sampler, &g_sampler);
    }

    HRESULT CreateRenderTarget()
    {
        g_rtv.Reset();
        ComPtr<ID3D11Texture2D> backBuffer;
        HRESULT hr = g_swapChain->GetBuffer(0, IID_PPV_ARGS(&backBuffer));
        if (FAILED(hr)) return hr;
        return g_device->CreateRenderTargetView(backBuffer.Get(), nullptr, &g_rtv);
    }

    HRESULT CreateGraphics(HWND window)
    {
        UINT flags = D3D11_CREATE_DEVICE_BGRA_SUPPORT;
        D3D_FEATURE_LEVEL levels[] = {
            D3D_FEATURE_LEVEL_11_0,
            D3D_FEATURE_LEVEL_10_1, D3D_FEATURE_LEVEL_10_0
        };
        D3D_FEATURE_LEVEL selected;
        HRESULT hr = D3D11CreateDevice(nullptr, D3D_DRIVER_TYPE_HARDWARE, nullptr,
            flags, levels, ARRAYSIZE(levels), D3D11_SDK_VERSION,
            &g_device, &selected, &g_context);
        if (FAILED(hr)) return hr;

        ComPtr<ID3D10Multithread> multithread;
        if (SUCCEEDED(g_device.As(&multithread))) multithread->SetMultithreadProtected(TRUE);

        RECT bounds = MonitorRectFor(g_target);
        g_monitorWidth = static_cast<UINT>(bounds.right - bounds.left);
        g_monitorHeight = static_cast<UINT>(bounds.bottom - bounds.top);
        if (!g_monitorWidth || !g_monitorHeight) return E_FAIL;

        ComPtr<IDXGIDevice> dxgiDevice;
        hr = g_device.As(&dxgiDevice);
        if (FAILED(hr)) return hr;
        hr = DCompositionCreateDevice(dxgiDevice.Get(), IID_PPV_ARGS(&g_composition));
        if (FAILED(hr)) return hr;
        hr = g_composition->CreateTargetForHwnd(g_overlay, TRUE, &g_compositionTarget);
        if (FAILED(hr)) return hr;
        hr = g_composition->CreateVisual(&g_visual);
        if (FAILED(hr)) return hr;

        ComPtr<IDXGIAdapter> adapter;
        hr = dxgiDevice->GetAdapter(&adapter);
        if (FAILED(hr)) return hr;
        ComPtr<IDXGIFactory2> factory;
        hr = adapter->GetParent(IID_PPV_ARGS(&factory));
        if (FAILED(hr)) return hr;

        DXGI_SWAP_CHAIN_DESC1 desc = {};
        desc.Width = g_monitorWidth;
        desc.Height = g_monitorHeight;
        desc.Format = DXGI_FORMAT_B8G8R8A8_UNORM;
        desc.Stereo = FALSE;
        desc.SampleDesc.Count = 1;
        desc.BufferUsage = DXGI_USAGE_RENDER_TARGET_OUTPUT;
        desc.BufferCount = 2;
        desc.Scaling = DXGI_SCALING_STRETCH;
        desc.SwapEffect = DXGI_SWAP_EFFECT_FLIP_SEQUENTIAL;
        desc.AlphaMode = DXGI_ALPHA_MODE_PREMULTIPLIED;
        hr = factory->CreateSwapChainForComposition(g_device.Get(), &desc, nullptr, &g_swapChain);
        if (FAILED(hr)) return hr;
        hr = g_visual->SetContent(g_swapChain.Get());
        if (FAILED(hr)) return hr;
        hr = g_compositionTarget->SetRoot(g_visual.Get());
        if (FAILED(hr)) return hr;
        hr = CreateRenderTarget();
        if (FAILED(hr)) return hr;
        hr = CreateShadersAndSampler();
        if (FAILED(hr)) return hr;
        return g_composition->Commit();
    }

    HRESULT EnsureCaptureTexture(ID3D11Texture2D* source, UINT width, UINT height)
    {
        D3D11_TEXTURE2D_DESC desc = {};
        source->GetDesc(&desc);
        if (!width || !height) return E_INVALIDARG;
        if (desc.Width != width || desc.Height != height) return E_INVALIDARG;
        if (g_captureTexture)
        {
            D3D11_TEXTURE2D_DESC existing = {};
            g_captureTexture->GetDesc(&existing);
            if (existing.Width == width && existing.Height == height && existing.Format == desc.Format) return S_OK;
        }

        ComPtr<ID3D11ShaderResourceView> oldView = std::move(g_captureView);
        ComPtr<ID3D11Texture2D> oldTexture = std::move(g_captureTexture);
        desc.BindFlags = D3D11_BIND_SHADER_RESOURCE;
        desc.MiscFlags = 0;
        desc.CPUAccessFlags = 0;
        desc.Usage = D3D11_USAGE_DEFAULT;
        HRESULT hr = g_device->CreateTexture2D(&desc, nullptr, &g_captureTexture);
        if (FAILED(hr)) return hr;
        return g_device->CreateShaderResourceView(g_captureTexture.Get(), nullptr, &g_captureView);
    }

    HRESULT CreateCapture(HWND window)
    {
        if (!GraphicsCaptureSession::IsSupported()) return E_NOTIMPL;
        auto interop = get_activation_factory<GraphicsCaptureItem, IGraphicsCaptureItemInterop>();
        HRESULT itemHr = interop->CreateForWindow(window, guid_of<GraphicsCaptureItem>(),
            put_abi(g_captureItem));
        if (FAILED(itemHr)) return itemHr;

        ComPtr<IDXGIDevice> dxgiDevice;
        HRESULT hr = g_device.As(&dxgiDevice);
        if (FAILED(hr)) return hr;
        ComPtr<IInspectable> inspectableDevice;
        hr = CreateDirect3D11DeviceFromDXGIDevice(dxgiDevice.Get(), inspectableDevice.GetAddressOf());
        if (FAILED(hr)) return hr;
        winrt::Windows::Graphics::DirectX::Direct3D11::IDirect3DDevice winrtDevice{ nullptr };
        hr = inspectableDevice->QueryInterface(
            winrt::guid_of<winrt::Windows::Graphics::DirectX::Direct3D11::IDirect3DDevice>(),
            reinterpret_cast<void**>(winrt::put_abi(winrtDevice)));
        if (FAILED(hr)) return hr;

        auto size = g_captureItem.Size();
        if (size.Width <= 0 || size.Height <= 0) return E_FAIL;
        g_framePool = Direct3D11CaptureFramePool::CreateFreeThreaded(
            winrtDevice, DirectXPixelFormat::B8G8R8A8UIntNormalized, 3, size);
        g_frameToken = g_framePool.FrameArrived([](Direct3D11CaptureFramePool const& sender, winrt::Windows::Foundation::IInspectable const&)
        {
            try
            {
                auto frame = sender.TryGetNextFrame();
                if (!frame) return;
                auto access = frame.Surface().as<::Windows::Graphics::DirectX::Direct3D11::IDirect3DDxgiInterfaceAccess>();
                ComPtr<ID3D11Texture2D> source;
                HRESULT hr = access->GetInterface(IID_PPV_ARGS(&source));
                if (FAILED(hr)) return;
                auto content = frame.ContentSize();
                std::lock_guard<std::mutex> lock(g_frameMutex);
                hr = EnsureCaptureTexture(source.Get(), static_cast<UINT>(content.Width), static_cast<UINT>(content.Height));
                if (SUCCEEDED(hr))
                {
                    g_context->CopyResource(g_captureTexture.Get(), source.Get());
                    if (g_frameReady) SetEvent(g_frameReady);
                }
            }
            catch (...) { }
        });
        g_hasFrameToken = true;
        g_closedToken = g_captureItem.Closed([](GraphicsCaptureItem const&, winrt::Windows::Foundation::IInspectable const&)
        {
            if (g_owner) PostMessageW(g_owner, kWmQuit, 0, 0);
        });
        g_hasClosedToken = true;
        g_session = g_framePool.CreateCaptureSession(g_captureItem);
        try { g_session.IsCursorCaptureEnabled(false); } catch (...) { }
        g_session.StartCapture();
        return S_OK;
    }

    void StopCapture()
    {
        try
        {
            if (g_session) g_session.Close();
            if (g_hasFrameToken && g_framePool) g_framePool.FrameArrived(g_frameToken);
            if (g_hasClosedToken && g_captureItem) g_captureItem.Closed(g_closedToken);
            if (g_framePool) g_framePool.Close();
        }
        catch (...) { }
        g_hasFrameToken = false;
        g_hasClosedToken = false;
        g_session = nullptr;
        g_framePool = nullptr;
        g_captureItem = nullptr;
        ComPtr<ID3D11Texture2D> oldTexture;
        ComPtr<ID3D11ShaderResourceView> oldView;
        {
            std::lock_guard<std::mutex> lock(g_frameMutex);
            oldView = std::move(g_captureView);
            oldTexture = std::move(g_captureTexture);
        }
        oldView.Reset();
        oldTexture.Reset();
    }

    HRESULT ResizeMonitor()
    {
        RECT bounds = MonitorRectFor(g_target);
        UINT width = static_cast<UINT>(bounds.right - bounds.left);
        UINT height = static_cast<UINT>(bounds.bottom - bounds.top);
        if (!width || !height) return E_FAIL;
        SetWindowPos(g_overlay, HWND_TOPMOST, bounds.left, bounds.top, width, height,
            SWP_NOACTIVATE | SWP_NOZORDER | SWP_SHOWWINDOW);
        if (width == g_monitorWidth && height == g_monitorHeight) return S_OK;
        g_rtv.Reset();
        HRESULT hr = g_swapChain->ResizeBuffers(0, width, height, DXGI_FORMAT_UNKNOWN, 0);
        if (FAILED(hr)) return hr;
        g_monitorWidth = width;
        g_monitorHeight = height;
        return CreateRenderTarget();
    }

    void Render()
    {
        if (!g_active || !g_context || !g_rtv || !g_swapChain) return;
        ComPtr<ID3D11ShaderResourceView> view;
        {
            std::lock_guard<std::mutex> lock(g_frameMutex);
            view = g_captureView;
        }
        if (!view) return;

        float clear[] = { 0.f, 0.f, 0.f, 0.f };
        g_context->OMSetRenderTargets(1, g_rtv.GetAddressOf(), nullptr);
        g_context->ClearRenderTargetView(g_rtv.Get(), clear);
        D3D11_VIEWPORT viewport = {};
        viewport.Width = static_cast<float>(g_monitorWidth);
        viewport.Height = static_cast<float>(g_monitorHeight);
        viewport.MinDepth = 0.f;
        viewport.MaxDepth = 1.f;
        g_context->RSSetViewports(1, &viewport);
        g_context->IASetPrimitiveTopology(D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
        g_context->VSSetShader(g_vertexShader.Get(), nullptr, 0);
        g_context->PSSetShader(g_pixelShader.Get(), nullptr, 0);
        ID3D11ShaderResourceView* rawView = view.Get();
        ID3D11SamplerState* sampler = g_sampler.Get();
        g_context->PSSetShaderResources(0, 1, &rawView);
        g_context->PSSetSamplers(0, 1, &sampler);
        g_context->Draw(3, 0);
        ID3D11ShaderResourceView* nullView = nullptr;
        g_context->PSSetShaderResources(0, 1, &nullView);
        HRESULT hr = g_swapChain->Present(0, DXGI_PRESENT_DO_NOT_WAIT);
        if (hr == DXGI_ERROR_WAS_STILL_DRAWING) return;
        if (FAILED(hr))
        {
            SetError(L"Ошибка представления кадра Direct3D.");
            PostMessageW(g_owner, WM_CLOSE, 0, 0);
        }
    }

    void DisableStretch();

    HRESULT EnableStretch()
    {
        if (!IsWindow(g_target)) return E_INVALIDARG;
        if (IsIconic(g_target)) ShowWindow(g_target, SW_RESTORE);
        SaveWindowState();
        RECT monitor = MonitorRectFor(g_target);
        LONG_PTR style = g_oldStyle;
        style &= ~(WS_CAPTION | WS_THICKFRAME | WS_SYSMENU | WS_MINIMIZEBOX | WS_MAXIMIZEBOX);
        style |= WS_POPUP;
        SetWindowLongPtrW(g_target, GWL_STYLE, style);
        HRESULT windowError = S_OK;
        if (!SetWindowPos(g_target, nullptr, monitor.left, monitor.top, kSourceWidth, kSourceHeight,
            SWP_FRAMECHANGED | SWP_NOZORDER | SWP_SHOWWINDOW))
            windowError = HRESULT_FROM_WIN32(GetLastError());
        SetForegroundWindow(g_target);

        HRESULT hr = CreateCapture(g_target);
        if (FAILED(hr))
        {
            StopCapture();
            RestoreWindowState();
            return hr;
        }
        if (FAILED(windowError))
        {
            StopCapture();
            RestoreWindowState();
            return windowError;
        }
        g_active = true;
        if (g_stateEvent) SetEvent(g_stateEvent);
        ShowWindow(g_overlay, SW_SHOWNOACTIVATE);
        SetWindowPos(g_overlay, HWND_TOPMOST, monitor.left, monitor.top,
            monitor.right - monitor.left, monitor.bottom - monitor.top,
            SWP_NOACTIVATE | SWP_SHOWWINDOW);
        hr = g_composition->Commit();
        if (FAILED(hr))
        {
            DisableStretch();
            return hr;
        }
        return windowError;
    }

    void DisableStretch()
    {
        g_active = false;
        if (g_stateEvent) ResetEvent(g_stateEvent);
        if (g_overlay) ShowWindow(g_overlay, SW_HIDE);
        StopCapture();
        if (g_hasSavedWindow)
        {
            LONG_PTR currentStyle = IsWindow(g_target) ? GetWindowLongPtrW(g_target, GWL_STYLE) : 0;
            if (IsWindow(g_target) && (currentStyle & WS_POPUP) != 0)
                RestoreWindowState();
            else
                g_hasSavedWindow = false;
        }
        if (IsWindow(g_target)) SetForegroundWindow(g_target);
    }

    LRESULT CALLBACK OverlayProc(HWND window, UINT message, WPARAM wParam, LPARAM lParam)
    {
        if (message == WM_NCHITTEST) return HTTRANSPARENT;
        if (message == WM_MOUSEACTIVATE) return MA_NOACTIVATE;
        if (message == kWmDisplayChange)
        {
            RECT monitor = MonitorRectFor(g_target);
            LONG_PTR targetStyle = GetWindowLongPtrW(g_target, GWL_STYLE);
            if ((targetStyle & WS_POPUP) != 0)
            {
                SetWindowPos(g_target, nullptr, monitor.left, monitor.top, kSourceWidth, kSourceHeight,
                    SWP_FRAMECHANGED | SWP_NOZORDER | SWP_NOACTIVATE | SWP_SHOWWINDOW);
            }
            if (FAILED(ResizeMonitor()))
            {
                SetError(L"Не удалось изменить размер окна предпросмотра после смены монитора.");
                PostMessageW(g_owner, WM_CLOSE, 0, 0);
            }
            return 0;
        }
        return DefWindowProcW(window, message, wParam, lParam);
    }

    LRESULT CALLBACK OwnerProc(HWND window, UINT message, WPARAM wParam, LPARAM lParam)
    {
        if (message == WM_CLOSE || message == kWmQuit)
        {
            PostQuitMessage(0);
            return 0;
        }
        return DefWindowProcW(window, message, wParam, lParam);
    }

    bool RegisterClasses(HINSTANCE instance)
    {
        WNDCLASSEXW overlay = {};
        overlay.cbSize = sizeof(overlay);
        overlay.lpfnWndProc = OverlayProc;
        overlay.hInstance = instance;
        overlay.lpszClassName = L"GameHelper.StretchOverlay.Window";
        if (!RegisterClassExW(&overlay) && GetLastError() != ERROR_CLASS_ALREADY_EXISTS) return false;

        WNDCLASSEXW owner = {};
        owner.cbSize = sizeof(owner);
        owner.lpfnWndProc = OwnerProc;
        owner.hInstance = instance;
        owner.lpszClassName = L"GameHelper.StretchOverlay.Controller";
        if (!RegisterClassExW(&owner) && GetLastError() != ERROR_CLASS_ALREADY_EXISTS) return false;
        return true;
    }

    HRESULT CreateWindows(HINSTANCE instance)
    {
        if (!RegisterClasses(instance)) return HRESULT_FROM_WIN32(GetLastError());
        g_owner = CreateWindowExW(WS_EX_TOOLWINDOW, L"GameHelper.StretchOverlay.Controller",
            L"GameHelper.StretchController", WS_POPUP, 0, 0, 0, 0, nullptr, nullptr, instance, nullptr);
        if (!g_owner) return HRESULT_FROM_WIN32(GetLastError());

        RECT monitor = MonitorRectFor(g_target);
        DWORD exStyle = WS_EX_TOPMOST | WS_EX_TRANSPARENT | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW | WS_EX_LAYERED;
        g_overlay = CreateWindowExW(exStyle, L"GameHelper.StretchOverlay.Window",
            L"GameHelper Window Stretch", WS_POPUP,
            monitor.left, monitor.top, monitor.right - monitor.left, monitor.bottom - monitor.top,
            nullptr, nullptr, instance, nullptr);
        if (!g_overlay) return HRESULT_FROM_WIN32(GetLastError());
        if (!SetLayeredWindowAttributes(g_overlay, 0, 255, LWA_ALPHA)) return HRESULT_FROM_WIN32(GetLastError());
        return S_OK;
    }

    std::wstring WindowEventName(HWND window, const wchar_t* suffix)
    {
        wchar_t buffer[80] = {};
        swprintf_s(buffer, ARRAYSIZE(buffer), L"Local\\GameHelper.WindowStretch.%s.%llX", suffix,
            static_cast<unsigned long long>(reinterpret_cast<ULONG_PTR>(window)));
        return buffer;
    }

    bool ParseArguments(int argc, wchar_t** argv)
    {
        if (argc < 3) return false;
        wchar_t* end = nullptr;
        unsigned long long value = wcstoull(argv[1], &end, 0);
        if (end == argv[1] || *end != L'\0' || value == 0) return false;
        g_target = reinterpret_cast<HWND>(static_cast<ULONG_PTR>(value));
        end = nullptr;
        unsigned long parentPid = wcstoul(argv[2], &end, 10);
        if (end == argv[2] || *end != L'\0' || parentPid == 0) return false;
        return IsWindow(g_target) != FALSE;
    }

    bool GetWindowBuild(DWORD& build)
    {
        using RtlGetVersionFn = LONG(WINAPI*)(OSVERSIONINFOW*);
        HMODULE ntdll = GetModuleHandleW(L"ntdll.dll");
        if (!ntdll) return false;
        auto fn = reinterpret_cast<RtlGetVersionFn>(GetProcAddress(ntdll, "RtlGetVersion"));
        if (!fn) return false;
        OSVERSIONINFOEXW version = {};
        version.dwOSVersionInfoSize = sizeof(version);
        if (fn(reinterpret_cast<OSVERSIONINFOW*>(&version)) != 0) return false;
        build = version.dwBuildNumber;
        return true;
    }
}

int WINAPI wWinMain(HINSTANCE instance, HINSTANCE, PWSTR, int)
{
    SetProcessDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);
    int argc = 0;
    wchar_t** argv = CommandLineToArgvW(GetCommandLineW(), &argc);
    if (!argv) return 2;
    bool parsed = ParseArguments(argc, argv);
    unsigned long parentPid = parsed ? wcstoul(argv[2], nullptr, 10) : 0;
    LocalFree(argv);
    if (!parsed || parentPid == 0)
    {
        MessageBoxW(nullptr, L"Не удалось определить HWND игрового окна.", L"GameHelper", MB_OK | MB_ICONWARNING);
        return 2;
    }

    DWORD build = 0;
    if (!GetWindowBuild(build) || build < 18362)
    {
        MessageBoxW(nullptr,
            L"Захват окна GameHelper требует Windows 10 версии 1903 (сборка 18362) или новее.\n"
            L"Стандартное изменение размера окна в приложении доступно отдельно.",
            L"GameHelper · требования", MB_OK | MB_ICONINFORMATION);
        return 3;
    }

    int exitCode = 0;
    try
    {
        winrt::init_apartment(winrt::apartment_type::multi_threaded);
        g_parentProcess = OpenProcess(SYNCHRONIZE, FALSE, parentPid);
        g_stopEvent = OpenEventW(SYNCHRONIZE, FALSE, WindowEventName(g_target, L"Stop").c_str());
        g_readyEvent = OpenEventW(EVENT_MODIFY_STATE, FALSE, WindowEventName(g_target, L"Ready").c_str());
        g_stateEvent = OpenEventW(EVENT_MODIFY_STATE, FALSE, WindowEventName(g_target, L"State").c_str());
        g_toggleEvent = OpenEventW(SYNCHRONIZE, FALSE, WindowEventName(g_target, L"Toggle").c_str());
        if (!g_parentProcess || !g_stopEvent || !g_readyEvent || !g_stateEvent || !g_toggleEvent) throw winrt::hresult_error(HRESULT_FROM_WIN32(GetLastError()), L"GameHelper не смог открыть события управления захватом.");
        g_frameReady = CreateEventW(nullptr, FALSE, FALSE, nullptr);
        if (!g_frameReady) throw winrt::hresult_error(HRESULT_FROM_WIN32(GetLastError()), L"Не удалось создать событие кадра.");
        HRESULT hr = CreateWindows(instance);
        if (FAILED(hr)) throw winrt::hresult_error(hr, L"Не удалось создать прозрачное окно DirectComposition.");
        hr = CreateGraphics(g_overlay);
        if (FAILED(hr)) throw winrt::hresult_error(hr, L"Не удалось инициализировать Direct3D 11.");

        hr = EnableStretch();
        if (FAILED(hr)) throw winrt::hresult_error(hr,
            L"Не удалось запустить Windows Graphics Capture для этого окна. Проверьте оконный или безрамочный режим игры.");
        SetEvent(g_readyEvent);

        MSG message = {};
        HANDLE waits[4] = { g_frameReady, g_stopEvent, g_parentProcess, g_toggleEvent };
        bool quit = false;
        while (!quit)
        {
            DWORD result = MsgWaitForMultipleObjectsEx(4, waits, INFINITE, QS_ALLINPUT, MWMO_INPUTAVAILABLE);
            if (result == WAIT_OBJECT_0)
            {
                if (g_active) Render();
                continue;
            }
            if (result == WAIT_OBJECT_0 + 1 || result == WAIT_OBJECT_0 + 2)
            {
                quit = true;
                break;
            }
            if (result == WAIT_OBJECT_0 + 3)
            {
                if (g_active) DisableStretch();
                else
                {
                    HRESULT toggleHr = EnableStretch();
                    if (FAILED(toggleHr))
                    {
                        SetError(L"Не удалось возобновить захват этого окна.");
                        PostMessageW(g_owner, kWmQuit, 0, 0);
                    }
                }
                continue;
            }
            if (result == WAIT_OBJECT_0 + 4)
            {
                while (PeekMessageW(&message, nullptr, 0, 0, PM_REMOVE))
                {
                    if (message.message == WM_QUIT) { quit = true; break; }
                    TranslateMessage(&message);
                    DispatchMessageW(&message);
                }
                continue;
            }
            if (result == WAIT_FAILED) throw winrt::hresult_error(HRESULT_FROM_WIN32(GetLastError()));
        }
    }
    catch (winrt::hresult_error const&)
    {
        exitCode = 4;
    }
    catch (...)
    {
        exitCode = 5;
    }

    DisableStretch();
    if (g_overlay) DestroyWindow(g_overlay);
    if (g_owner) DestroyWindow(g_owner);
    if (g_frameReady) { CloseHandle(g_frameReady); g_frameReady = nullptr; }
    if (g_stopEvent) { CloseHandle(g_stopEvent); g_stopEvent = nullptr; }
    if (g_readyEvent) { CloseHandle(g_readyEvent); g_readyEvent = nullptr; }
    if (g_stateEvent) { CloseHandle(g_stateEvent); g_stateEvent = nullptr; }
    if (g_toggleEvent) { CloseHandle(g_toggleEvent); g_toggleEvent = nullptr; }
    if (g_parentProcess) { CloseHandle(g_parentProcess); g_parentProcess = nullptr; }
    g_visual.Reset();
    g_compositionTarget.Reset();
    g_composition.Reset();
    g_rtv.Reset();
    g_swapChain.Reset();
    g_sampler.Reset();
    g_pixelShader.Reset();
    g_vertexShader.Reset();
    g_context.Reset();
    g_device.Reset();
    winrt::uninit_apartment();
    return exitCode;
}
