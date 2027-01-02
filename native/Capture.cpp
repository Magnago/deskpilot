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
#include <atomic>
#include <chrono>
#include <memory>
#include <mutex>
using namespace winrt;
using namespace winrt::Windows::Graphics;
using namespace winrt::Windows::Graphics::Capture;
using namespace winrt::Windows::Graphics::DirectX;
using namespace winrt::Windows::Graphics::DirectX::Direct3D11;

// Windows draws a border around a captured window. A program may ask to work without it.
// 0 not asked, 1 without the border, 2 refused or not available on this version of Windows.
std::atomic<bool> plain{false};
std::atomic<int> border{0};
void hide_border(GraphicsCaptureSession const& session){
    try{
        static std::once_flag asked;
        std::call_once(asked,[]{
            auto request=GraphicsCaptureAccess::RequestAccessAsync(GraphicsCaptureAccessKind::Borderless);
            request.wait_for(std::chrono::milliseconds(1500));
        });
        session.IsBorderRequired(false);
        border=session.IsBorderRequired()?2:1;
    }catch(...){border=2;}
}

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
        if(plain)hide_border(session);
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
// Applies to captures opened from now on. Returns what happened at the last one.
extern "C" __declspec(dllexport) int PlainCapture(BOOL on) noexcept {plain=on!=FALSE;return border;}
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

// Read only a short labelled clock from a local, already protected crop.
// No general OCR strings are returned to the caller or retained.
#include <winrt/Windows.Globalization.h>
#include <winrt/Windows.Graphics.Imaging.h>
#include <winrt/Windows.Media.Ocr.h>
#include <winrt/Windows.Security.Cryptography.h>
#include <winrt/Windows.Storage.Streams.h>
#include <winrt/Windows.Foundation.Collections.h>
#include <string>
namespace {
int read_clock(BYTE* bgra, int width, int height, RECT& box) {
    using namespace winrt::Windows::Graphics::Imaging;
    using namespace winrt::Windows::Media::Ocr;
    using winrt::Windows::Security::Cryptography::CryptographicBuffer;
    auto engine=OcrEngine::TryCreateFromUserProfileLanguages();
    if(!engine)return -1;
    auto buffer=CryptographicBuffer::CreateFromByteArray(array_view<uint8_t const>(bgra,bgra+4*width*height));
    auto image=SoftwareBitmap::CreateCopyFromBuffer(buffer,BitmapPixelFormat::Bgra8,width,height,BitmapAlphaMode::Ignore);
    auto result=engine.RecognizeAsync(image).get();
    int found=-1;
    for(auto const& line:result.Lines()){
        auto words=line.Words();
        if(words.Size()!=2)continue;
        auto label=words.GetAt(0).Text();
        if(label!=L"Clock"&&label!=L"Clock:"&&label!=L"Rel\u00f3gio"&&label!=L"Rel\u00f3gio:")continue;
        auto word=words.GetAt(1);
        auto value=word.Text();
        if(value.size()!=8||value[2]!=L':'||value[5]!=L':')continue;
        for(int i:{0,1,3,4,6,7})if(value[i]<L'0'||value[i]>L'9')return -1;
        auto part=[&](int i){return (value[i]-L'0')*10+value[i+1]-L'0';};
        int h=part(0),m=part(3),s=part(6);
        if(h>=24||m>=60||s>=60||found>=0)return -1;
        found=h*3600+m*60+s;
        auto b=word.BoundingRect();
        box={LONG(b.X),LONG(b.Y),LONG(b.X+b.Width),LONG(b.Y+b.Height)};
    }
    return found;
}
}
extern "C" __declspec(dllexport) int ReadClock(BYTE* bgra,int width,int height,RECT* box) noexcept {
    if(!box||!bgra||width<=0||height<=0||width>1600||height>480)return -1;
    if(FAILED(RoInitialize(RO_INIT_MULTITHREADED)))return -1;
    int value=-1;
    try{value=read_clock(bgra,width,height,*box);}catch(...){}
    RoUninitialize();
    return value;
}

// Optional local reading estimate on the protected frame only. Keep the
// recognition strings inside this call. Return per-run IDs of overlapping phrases.
#include <functional>
#include <vector>
#include <cwctype>
struct ProsePhrase { uint64_t id; int words; int overlap; };
extern "C" __declspec(dllexport) int CountProsePhrases(BYTE* bgra,int width,int height,uint64_t salt,
                                               ProsePhrase* output,int capacity) noexcept {
    if(!output||!bgra||width<=0||height<=0||width>4096||height>4096||capacity<=0||capacity>4096)return -1;
    if(FAILED(RoInitialize(RO_INIT_MULTITHREADED)))return -1;
    int count=-1;
    try{
        using namespace winrt::Windows::Graphics::Imaging;
        using namespace winrt::Windows::Media::Ocr;
        using winrt::Windows::Security::Cryptography::CryptographicBuffer;
        if(auto engine=OcrEngine::TryCreateFromUserProfileLanguages()){
            auto buffer=CryptographicBuffer::CreateFromByteArray(array_view<uint8_t const>(bgra,bgra+4*width*height));
            auto image=SoftwareBitmap::CreateCopyFromBuffer(buffer,BitmapPixelFormat::Bgra8,width,height,BitmapAlphaMode::Ignore);
            auto result=engine.RecognizeAsync(image).get();
            count=0;
            const auto prefix=std::to_wstring(salt);
            std::wstring window[5];
            int used=0;
            for(auto const& line:result.Lines()){
                auto words=line.Words();
                if(words.Size()<5||words.Size()>80){used=0;continue;}
                // Line wrapping may change without any new text. Retain only
                // a moving five-word window, never emit single-word IDs.
                for(auto const& word:words){
                    window[used%5]=word.Text().c_str();
                    if(++used<5)continue;
                    std::wstring phrase=prefix;
                    for(int i=0;i<5;i++){
                        phrase+=L'\x1f';
                        phrase+=window[(used+i)%5];
                    }
                    output[count++]={std::hash<std::wstring>{}(phrase),5,used==5?0:4};
                    if(count==capacity)break;
                }
                if(count==capacity)break;
            }
        }
    }catch(...){count=-1;}
    RoUninitialize();
    return count;
}

// Optional local reading estimate for pages that are not one long text. Reports where
// each line is, and IDs of overlapping three-word runs in it, so that short labels and
// answer choices count too. The recognition strings never leave this call.
struct ScreenRun { uint64_t id; int line; int words; int top; int bottom; int asks; };
extern "C" __declspec(dllexport) int ReadScreenLines(BYTE* bgra,int width,int height,uint64_t salt,
                                               ScreenRun* output,int capacity) noexcept {
    if(!output||!bgra||width<=0||height<=0||width>4096||height>4096||capacity<=0||capacity>4096)return -1;
    if(FAILED(RoInitialize(RO_INIT_MULTITHREADED)))return -1;
    int count=-1;
    try{
        using namespace winrt::Windows::Graphics::Imaging;
        using namespace winrt::Windows::Media::Ocr;
        using winrt::Windows::Security::Cryptography::CryptographicBuffer;
        if(auto engine=OcrEngine::TryCreateFromUserProfileLanguages()){
            auto buffer=CryptographicBuffer::CreateFromByteArray(array_view<uint8_t const>(bgra,bgra+4*width*height));
            auto image=SoftwareBitmap::CreateCopyFromBuffer(buffer,BitmapPixelFormat::Bgra8,width,height,BitmapAlphaMode::Ignore);
            auto result=engine.RecognizeAsync(image).get();
            count=0;
            const auto prefix=std::to_wstring(salt);
            int number=0;
            for(auto const& line:result.Lines()){
                std::vector<std::wstring> words;
                float top=float(height),bottom=0;
                bool asks=false;
                for(auto const& word:line.Words()){
                    std::wstring plain;
                    for(wchar_t c:std::wstring_view(word.Text())){
                        if(c==L'?'||c==L'\uff1f')asks=true;
                        if(iswalnum(c)||c>=0x3040)plain+=towlower(c);
                    }
                    // A radio button or a checkbox is often read as one stray letter,
                    // and as another one after it is marked.
                    if(plain.empty()||plain.size()==1&&words.empty()&&!iswdigit(plain[0]))continue;
                    words.push_back(std::move(plain));
                    auto box=word.BoundingRect();
                    top=(std::min)(top,box.Y);bottom=(std::max)(bottom,box.Y+box.Height);
                }
                if(words.empty())continue;
                const int runs=words.size()<=3?1:int(words.size())-2;
                for(int i=0;i<runs&&count<capacity;i++){
                    std::wstring phrase=prefix;
                    for(size_t k=i;k<words.size()&&k<size_t(i)+3;k++){phrase+=L'\x1f';phrase+=words[k];}
                    output[count++]={std::hash<std::wstring>{}(phrase),number,int(words.size()),int(top),int(bottom),asks};
                }
                number++;
                if(count==capacity)break;
            }
        }
    }catch(...){count=-1;}
    RoUninitialize();
    return count;
}
