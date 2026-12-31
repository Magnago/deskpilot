#define NOMINMAX
#include <windows.h>
#include <dwmapi.h>
#include <dispatcherqueue.h>
#include <windows.ui.composition.interop.h>
#include <memory>
#include <winrt/Windows.Foundation.h>
#include <winrt/Windows.Foundation.Numerics.h>
#include <winrt/Windows.System.h>
#include <winrt/Windows.UI.Composition.h>
#include <winrt/Windows.UI.Composition.Desktop.h>
using namespace winrt;
using namespace winrt::Windows::UI::Composition;

// Blurs what is behind one window, inside a rounded shape. Windows does the blurring
// while it draws the screen. No pixels are read, kept or handed to DeskPilot.
struct Glass {
    Desktop::DesktopWindowTarget target{nullptr};
    SpriteVisual sheet{nullptr};
    CompositionRoundedRectangleGeometry shape{nullptr};
};
static thread_local winrt::Windows::System::DispatcherQueueController queue{nullptr};
static thread_local Compositor compositor{nullptr};

extern "C" __declspec(dllexport) HRESULT OpenGlass(HWND window,Glass** out) noexcept {
    if(!out)return E_POINTER;
    *out=nullptr;
    try{
        if(!compositor){
            if(!winrt::Windows::System::DispatcherQueue::GetForCurrentThread()){
                DispatcherQueueOptions options{sizeof(options),DQTYPE_THREAD_CURRENT,DQTAT_COM_NONE};
                check_hresult(CreateDispatcherQueueController(options,
                    reinterpret_cast<ABI::Windows::System::IDispatcherQueueController**>(put_abi(queue))));
            }
            compositor=Compositor();
        }
        BOOL yes=TRUE;
        check_hresult(DwmSetWindowAttribute(window,17,&yes,sizeof(yes))); // DWMWA_USE_HOSTBACKDROPBRUSH, Windows 11.
        auto glass=std::make_unique<Glass>();
        auto interop=compositor.as<ABI::Windows::UI::Composition::Desktop::ICompositorDesktopInterop>();
        check_hresult(interop->CreateDesktopWindowTarget(window,FALSE,
            reinterpret_cast<ABI::Windows::UI::Composition::Desktop::IDesktopWindowTarget**>(put_abi(glass->target))));
        glass->sheet=compositor.CreateSpriteVisual();
        glass->sheet.Brush(compositor.CreateHostBackdropBrush());
        glass->shape=compositor.CreateRoundedRectangleGeometry();
        glass->sheet.Clip(compositor.CreateGeometricClip(glass->shape));
        glass->target.Root(glass->sheet);
        *out=glass.release();
        return S_OK;
    }catch(...){return to_hresult();}
}
extern "C" __declspec(dllexport) HRESULT ShapeGlass(Glass* glass,float width,float height,float radius,float strength) noexcept {
    if(!glass)return E_POINTER;
    try{
        glass->sheet.Size({width,height});
        glass->shape.Size({width,height});
        glass->shape.CornerRadius({radius,radius});
        glass->sheet.Opacity(strength);
        return S_OK;
    }catch(...){return to_hresult();}
}
extern "C" __declspec(dllexport) void CloseGlass(Glass* glass) noexcept {
    if(!glass)return;
    try{glass->target.Root(nullptr);glass->target.Close();}catch(...){}
    delete glass;
}
