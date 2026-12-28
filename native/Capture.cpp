#define NOMINMAX
#include <windows.h>
#include <roapi.h>
#include <d3d11.h>
#include <dwmapi.h>
#include <windows.graphics.capture.interop.h>
#include <windows.graphics.directx.direct3d11.interop.h>
#include <winrt/Windows.Foundation.h>
#include <winrt/Windows.Graphics.Capture.h>
#include <winrt/Windows.Graphics.DirectX.Direct3D11.h>
#include <algorithm>
#include <memory>
using namespace winrt;
using namespace winrt::Windows::Graphics;
using namespace winrt::Windows::Graphics::Capture;
using namespace winrt::Windows::Graphics::DirectX;
using namespace winrt::Windows::Graphics::DirectX::Direct3D11;

// The same dedicated MTA thread opens, polls and releases this capture. Only
// pixels from the requested rectangle leave the GPU. Never capture a monitor.
struct Stream {
    HWND window;
    RECT bounds;
    DWORD process{};
    com_ptr<ID3D11Device> gpu;
    com_ptr<ID3D11DeviceContext> context;
    com_ptr<ID3D11Texture2D> staging;
    GraphicsCaptureItem item{nullptr};
    Direct3D11CaptureFramePool pool{nullptr};
    GraphicsCaptureSession session{nullptr};
    IDirect3DDevice device{nullptr};
    bool active(){
        RECT rect{};
        DWORD id{};
        GetWindowThreadProcessId(window,&id);
        return process && id==process && GetForegroundWindow()==window && !IsIconic(window)
            && GetWindowRect(window,&rect) && EqualRect(&bounds,&rect);
    }
    void start(HWND hwnd, RECT rect, DWORD pid){
        window=hwnd; bounds=rect; process=pid;
        if(!active() || !GraphicsCaptureSession::IsSupported())throw hresult_error(E_ACCESSDENIED);
        auto factory=get_activation_factory<GraphicsCaptureItem,IGraphicsCaptureItemInterop>();
        check_hresult(factory->CreateForWindow(hwnd,guid_of<GraphicsCaptureItem>(),put_abi(item)));
        check_hresult(D3D11CreateDevice(nullptr,D3D_DRIVER_TYPE_HARDWARE,nullptr,D3D11_CREATE_DEVICE_BGRA_SUPPORT,
            nullptr,0,D3D11_SDK_VERSION,gpu.put(),nullptr,context.put()));
        auto dxgi=gpu.as<IDXGIDevice>();
        com_ptr<::IInspectable> inspectable;
        check_hresult(CreateDirect3D11DeviceFromDXGIDevice(dxgi.get(),inspectable.put()));
        device=inspectable.as<IDirect3DDevice>();
        pool=Direct3D11CaptureFramePool::CreateFreeThreaded(device,DirectXPixelFormat::B8G8R8A8UIntNormalized,2,item.Size());
        session=pool.CreateCaptureSession(item);
        session.IsCursorCaptureEnabled(false);
        session.StartCapture();
    }
    ~Stream(){
        try{if(session)session.Close();}catch(...){}
        try{if(pool)pool.Close();}catch(...){}
        try{if(device)device.Close();}catch(...){}
    }
    HRESULT next(RECT area,BYTE* output,int stride,int width,int height,long long* stamp){
        if(!active()||!output||width<1||height<1||stride<width*4)return E_ACCESSDENIED;
        auto frame=pool.TryGetNextFrame();
        if(!frame)return S_FALSE;
        if(auto newer=pool.TryGetNextFrame())frame=std::move(newer);
        auto size=frame.ContentSize();
        auto matches=[&](RECT const& r){return size.Width==r.right-r.left&&size.Height==r.bottom-r.top;};
        RECT source=bounds;
        if(!matches(source)){
            check_hresult(DwmGetWindowAttribute(window,DWMWA_EXTENDED_FRAME_BOUNDS,&source,sizeof(source)));
            if(!matches(source))return E_BOUNDS;
        }
        RECT r{};
        if(!IntersectRect(&r,&area,&source))return E_BOUNDS;
        // For a complete app view DWM can omit invisible outer resize borders.
        if(!EqualRect(&area,&bounds)&&!EqualRect(&r,&area))return E_BOUNDS;
        auto access=frame.Surface().as<::Windows::Graphics::DirectX::Direct3D11::IDirect3DDxgiInterfaceAccess>();
        com_ptr<ID3D11Texture2D> texture;
        check_hresult(access->GetInterface(__uuidof(ID3D11Texture2D),texture.put_void()));
        D3D11_TEXTURE2D_DESC desc{};
        texture->GetDesc(&desc);
        if(size.Width>int(desc.Width)||size.Height>int(desc.Height)||desc.Format!=DXGI_FORMAT_B8G8R8A8_UNORM)return E_BOUNDS;
        UINT w=r.right-r.left,h=r.bottom-r.top;
        if(staging){
            D3D11_TEXTURE2D_DESC old{};
            staging->GetDesc(&old);
            if(old.Width!=w||old.Height!=h)staging=nullptr;
        }
        if(!staging){
            desc.Width=w;desc.Height=h;desc.Usage=D3D11_USAGE_STAGING;
            desc.CPUAccessFlags=D3D11_CPU_ACCESS_READ;desc.BindFlags=0;desc.MiscFlags=0;
            check_hresult(gpu->CreateTexture2D(&desc,nullptr,staging.put()));
        }
        UINT left=r.left-source.left,top=r.top-source.top;
        D3D11_BOX crop{left,top,0,left+w,top+h,1};
        context->CopySubresourceRegion(staging.get(),0,0,0,0,texture.get(),0,&crop);
        *stamp=frame.SystemRelativeTime().count();
        D3D11_MAPPED_SUBRESOURCE m{};
        check_hresult(context->Map(staging.get(),0,D3D11_MAP_READ,0,&m));
        for(int y=0;y<height;y++){
            auto row=reinterpret_cast<DWORD*>(static_cast<BYTE*>(m.pData)+(y*h/height)*m.RowPitch);
            auto dst=reinterpret_cast<DWORD*>(output+y*stride);
            if(int(w)==width)memcpy(dst,row,w*4);
            else for(int x=0;x<width;x++)dst[x]=row[x*w/width];
        }
        context->Unmap(staging.get(),0);
        return active()?S_OK:E_ACCESSDENIED;
    }
};
extern "C" __declspec(dllexport) HRESULT OpenStream(HWND hwnd,RECT bounds,DWORD pid,Stream** out) noexcept {
    *out=nullptr;
    auto hr=RoInitialize(RO_INIT_MULTITHREADED);
    if(FAILED(hr))return hr;
    try{
        auto s=std::make_unique<Stream>();
        s->start(hwnd,bounds,pid);
        *out=s.release();return S_OK;
    }catch(...){auto error=to_hresult();RoUninitialize();return error;}
}
extern "C" __declspec(dllexport) HRESULT ReadStream(Stream* stream,RECT area,BYTE* pixels,int stride,int w,int h,long long* stamp) noexcept {
    try{return stream->next(area,pixels,stride,w,h,stamp);}
    catch(...){return to_hresult();}
}
extern "C" __declspec(dllexport) void CloseStream(Stream* s) noexcept {
    if(s){delete s;RoUninitialize();}
}
