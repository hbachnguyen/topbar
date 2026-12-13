// DirectComposition renders the note snapshot independently of the WPF dispatcher.
#define NOMINMAX
#include <windows.h>
#include <d3d11.h>
#include <dcomp.h>
#include <wrl/client.h>
#include <array>
#include <algorithm>
#include <memory>

// MinGW's dcomp.h stops at IDCompositionVisualDebug. Match the Windows 10
// IDCompositionVisual3 vtable (MSVC orders overloaded methods in reverse).
struct Visual3 : IDCompositionVisualDebug {
    STDMETHOD(SetDepthMode)(int) PURE;
    STDMETHOD(SetOffsetZ)(IDCompositionAnimation*) PURE;
    STDMETHOD(SetOffsetZ)(float) PURE;
    STDMETHOD(SetOpacity)(IDCompositionAnimation*) PURE;
    STDMETHOD(SetOpacity)(float) PURE;
    STDMETHOD(SetTransform)(IDCompositionTransform3D*) PURE;
    STDMETHOD(SetTransform)(const D2D_MATRIX_4X4_F&) PURE;
    STDMETHOD(SetVisible)(BOOL) PURE;
};
constexpr GUID Visual3Id = {0x2775f462,0xb6c1,0x4015,{0xb0,0xbe,0xb3,0xe7,0xd6,0xa4,0x97,0x6d}};
using Microsoft::WRL::ComPtr;
namespace {
constexpr int Samples = 33;
using Curve = std::array<float, Samples>;
struct Edge { float left, right, y; };

void Check(HRESULT result) {
    if (FAILED(result)) throw result;
}

struct Overlay {
    HWND window = nullptr;
    ComPtr<ID3D11Device> graphics;
    ComPtr<ID3D11DeviceContext> context;
    ComPtr<IDCompositionDesktopDevice> device;
    ComPtr<IDCompositionTarget> target;
    ComPtr<IDCompositionSurface> image;
    int width = 0, height = 0;

    ~Overlay() {
        target.Reset();
        if (window) DestroyWindow(window);
    }

    void Initialize(HWND owner) {
        Check(D3D11CreateDevice(nullptr, D3D_DRIVER_TYPE_HARDWARE, nullptr,
            D3D11_CREATE_DEVICE_BGRA_SUPPORT, nullptr, 0, D3D11_SDK_VERSION,
            &graphics, nullptr, &context));
        ComPtr<IDXGIDevice> dxgi;
        Check(graphics.As(&dxgi));
        Check(DCompositionCreateDevice2(dxgi.Get(), IID_PPV_ARGS(&device)));
        window = CreateWindowExW(WS_EX_NOREDIRECTIONBITMAP | WS_EX_TRANSPARENT |
            WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE, L"STATIC", L"", WS_POPUP,
            0, 0, 0, 0, owner, nullptr, GetModuleHandle(nullptr), nullptr);
        if (!window) throw E_FAIL;
        Check(device->CreateTargetForHwnd(window, TRUE, &target));
    }

    void Upload(const BYTE* pixels, int w, int h) {
        if (!image || w != width || h != height) {
            Check(device->CreateSurface(w, h, DXGI_FORMAT_B8G8R8A8_UNORM,
                DXGI_ALPHA_MODE_PREMULTIPLIED, image.ReleaseAndGetAddressOf()));
            width = w;
            height = h;
        }
        POINT origin;
        ComPtr<IDXGISurface> surface;
        Check(image->BeginDraw(nullptr, IID_PPV_ARGS(&surface), &origin));
        ComPtr<ID3D11Texture2D> texture;
        HRESULT result = surface.As(&texture);
        if (SUCCEEDED(result)) {
            UINT x = origin.x, y = origin.y;
            D3D11_BOX region{x, y, 0, x + UINT(w), y + UINT(h), 1};
            context->UpdateSubresource(texture.Get(), 0, &region, pixels, w * 4, 0);
        }
        Check(image->EndDraw());
        Check(result);
    }

    // Cubic Hermite segments share tangents at their boundaries.
    ComPtr<IDCompositionAnimation> Animate(const Curve& values, double seconds) {
        ComPtr<IDCompositionAnimation> animation;
        Check(device->CreateAnimation(&animation));
        double step = seconds / (Samples - 1);
        for (int i = 0; i < Samples - 1; i++) {
            double delta = values[i+1] - values[i];
            double a = i ? (values[i+1] - values[i-1]) / 2 : delta;
            double b = i+2 < Samples ? (values[i+2] - values[i]) / 2 : delta;
            Check(animation->AddCubic(i * step, values[i], a / step,
                (3 * delta - 2 * a - b) / (step * step),
                (a + b - 2 * delta) / (step * step * step)));
        }
        Check(animation->End(seconds, values.back()));
        return animation;
    }

    void AddStrip(IDCompositionVisual* root, const Edge* edges, int rows, int row, double seconds) {
        int top = row * height / rows;
        int bottom = (row + 1) * height / rows;
        float h = float(bottom - top);
        ComPtr<IDCompositionVisual2> strip, content;
        Check(device->CreateVisual(&strip));
        Check(device->CreateVisual(&content));
        Check(content->SetContent(image.Get()));
        Check(content->SetOffsetY(float(-top)));
        Check(strip->AddVisual(content.Get(), FALSE, nullptr));
        Check(strip->SetClip(D2D_RECT_F{0, 0, float(width), h}));

        // Map the cropped rectangle onto two shared horizontal edges. Perspective
        // division at the lower edge lets its width differ from the upper edge.
        Curve scale, skew, stretch, perspective, left, y;
        for (int i = 0; i < Samples; ++i) {
            const auto& a = edges[i * (rows + 1) + row];
            const auto& b = edges[i * (rows + 1) + row + 1];
            float ratio = (a.right - a.left) / (b.right - b.left);
            scale[i] = (a.right - a.left) / width;
            skew[i] = (ratio * b.left - a.left) / h;
            stretch[i] = (ratio * b.y - a.y) / h;
            perspective[i] = (ratio - 1) / h;
            left[i] = a.left;
            y[i] = a.y;
        }
        ComPtr<IDCompositionMatrixTransform3D> matrix;
        Check(device->CreateMatrixTransform3D(&matrix));
        Check(matrix->SetMatrixElement(0, 0, Animate(scale, seconds).Get()));
        Check(matrix->SetMatrixElement(1, 0, Animate(skew, seconds).Get()));
        Check(matrix->SetMatrixElement(1, 1, Animate(stretch, seconds).Get()));
        Check(matrix->SetMatrixElement(1, 3, Animate(perspective, seconds).Get()));
        Check(matrix->SetMatrixElement(3, 0, Animate(left, seconds).Get()));
        Check(matrix->SetMatrixElement(3, 1, Animate(y, seconds).Get()));
        ComPtr<Visual3> visual;
        Check(strip->QueryInterface(Visual3Id, reinterpret_cast<void**>(visual.GetAddressOf())));
        Check(visual->SetTransform(matrix.Get()));
        Check(root->AddVisual(strip.Get(), TRUE, nullptr));
    }

    void Play(HWND owner, const Edge* edges, int rows, const float* alpha, double seconds) {
        ComPtr<IDCompositionVisual2> root;
        Check(device->CreateVisual(&root));
        Check(root->SetBitmapInterpolationMode(DCOMPOSITION_BITMAP_INTERPOLATION_MODE_LINEAR));
        for (int row = 0; row < rows; ++row)
            AddStrip(root.Get(), edges, rows, row, seconds);
        Curve opacity;
        std::copy_n(alpha, Samples, opacity.begin());
        ComPtr<IDCompositionEffectGroup> effect;
        Check(device->CreateEffectGroup(&effect));
        Check(effect->SetOpacity(Animate(opacity, seconds).Get()));
        Check(root->SetEffect(effect.Get()));
        RECT bounds;
        if (!GetWindowRect(owner, &bounds)) throw E_FAIL;
        Check(target->SetRoot(root.Get()));
        if (!SetWindowPos(window, HWND_TOP, bounds.left, bounds.top,
            bounds.right - bounds.left, bounds.bottom - bounds.top,
            SWP_NOACTIVATE | SWP_SHOWWINDOW)) throw E_FAIL;
        Check(device->Commit());
    }
};
std::unique_ptr<Overlay> overlay;
}

extern "C" __declspec(dllexport) HRESULT PlayGenie(HWND owner, const BYTE* pixels, int w, int h,
    const Edge* edges, int rows, int count, const float* alpha, double seconds) {
    if (count != Samples || rows < 1 || rows > h || seconds <= 0) return E_INVALIDARG;
    try {
        if (!overlay) {
            overlay = std::make_unique<Overlay>();
            overlay->Initialize(owner);
        }
        if (pixels) overlay->Upload(pixels, w, h);
        if (!overlay->image) throw E_FAIL;
        overlay->Play(owner, edges, rows, alpha, seconds);
        return S_OK;
    } catch (HRESULT result) {
        overlay.reset();
        return result;
    } catch (...) {
        overlay.reset();
        return E_FAIL;
    }
}

extern "C" __declspec(dllexport) void StopGenie(BOOL dispose) {
    if (!overlay) return;
    if (dispose) overlay.reset();
    else {
        ShowWindow(overlay->window, SW_HIDE);
        overlay->target->SetRoot(nullptr);
        overlay->device->Commit();
    }
}