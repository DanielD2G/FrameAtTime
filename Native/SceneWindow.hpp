#pragma once
#include <windows.h>
#include <windowsx.h>
#pragma comment(lib,"gdi32.lib")

namespace frame_at_time {
// Keep drawing outside the DXGI client area. No work is added to Present.
inline constexpr int headerHeight=36;
inline LRESULT CALLBACK sceneMessages(HWND window,UINT message,WPARAM key,LPARAM data) {
    if(message==WM_NCCALCSIZE) {
        auto& bounds=*reinterpret_cast<RECT*>(data);
        bounds.top+=headerHeight;
        return 0;
    }
    if(message==WM_NCHITTEST) {
        RECT bounds{};
        GetWindowRect(window,&bounds);
        if(GET_Y_LPARAM(data)<bounds.top+headerHeight)
            return GET_X_LPARAM(data)>=bounds.right-40 ? HTCLOSE : HTCAPTION;
        return HTCLIENT;
    }
    if(message==WM_NCLBUTTONDOWN && key==HTCLOSE) {
        PostMessageW(window,WM_CLOSE,0,0);
        return 0;
    }
    if(message==WM_NCPAINT || message==WM_NCACTIVATE) {
        const auto dc=GetWindowDC(window);
        if(!dc) return TRUE;
        RECT rect{};
        GetWindowRect(window,&rect);
        const int width=rect.right-rect.left;
        RECT header{0,0,width,headerHeight};
        SetDCBrushColor(dc,RGB(14,14,14));
        FillRect(dc,&header,static_cast<HBRUSH>(GetStockObject(DC_BRUSH)));
        wchar_t title[256]{};
        GetWindowTextW(window,title,256);
        auto font=CreateFontW(-15,0,0,0,FW_SEMIBOLD,FALSE,FALSE,FALSE,DEFAULT_CHARSET,
            OUT_DEFAULT_PRECIS,CLIP_DEFAULT_PRECIS,CLEARTYPE_QUALITY,DEFAULT_PITCH,L"Segoe UI");
        auto old=SelectObject(dc,font);
        SetBkMode(dc,TRANSPARENT);
        SetTextColor(dc,RGB(232,232,232));
        header.left=14;
        header.right=width-40;
        DrawTextW(dc,title,-1,&header,DT_SINGLELINE|DT_VCENTER|DT_END_ELLIPSIS|DT_NOPREFIX);
        SelectObject(dc,old);
        DeleteObject(font);
        old=SelectObject(dc,GetStockObject(DC_PEN));
        SetDCPenColor(dc,RGB(204,204,204));
        MoveToEx(dc,width-25,13,nullptr); LineTo(dc,width-14,24);
        MoveToEx(dc,width-25,23,nullptr); LineTo(dc,width-14,12);
        SelectObject(dc,old);
        ReleaseDC(window,dc);
        return TRUE;
    }
    return DefWindowProcW(window,message,key,data);
}

inline HWND sceneWindow(DWORD extended,const wchar_t* title,int x,int y,int width,int height) {
    WNDCLASSW cls{};
    cls.lpfnWndProc=sceneMessages;
    cls.hInstance=GetModuleHandleW(nullptr);
    cls.hCursor=LoadCursorW(nullptr,MAKEINTRESOURCEW(32512));
    cls.lpszClassName=L"FrameAtTimeScene";
    if(!RegisterClassW(&cls) && GetLastError()!=ERROR_CLASS_ALREADY_EXISTS) return nullptr;
    return CreateWindowExW(extended,cls.lpszClassName,title,WS_POPUP|WS_CLIPCHILDREN,
        x,y,width,height,nullptr,nullptr,cls.hInstance,nullptr);
}
}
