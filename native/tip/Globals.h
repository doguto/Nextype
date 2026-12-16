// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Meltype Contributors
//
// stub (MeltypeTip.dll) の定義と、stub と impl (MeltypeTipImpl.dll・Rust) の ABI。
// impl と共有する値 (CLSID・ABI) は impl\src\tip\guids.rs にもあるので、変えたら両方を変える。

#pragma once

#ifndef WIN32_LEAN_AND_MEAN
#define WIN32_LEAN_AND_MEAN
#endif
#ifndef NOMINMAX
#define NOMINMAX
#endif
#include <windows.h>
#include <msctf.h>
#include <ctffunc.h>
#include <olectl.h>
#include <string>
#include <vector>

namespace meltype {

// テキストサービスの CLSID (COM のクラス)
// {41625C54-CE78-40D8-B935-D1198CED5F01}
inline constexpr CLSID CLSID_TextService = {0x41625c54, 0xce78, 0x40d8, {0xb9, 0x35, 0xd1, 0x19, 0x8c, 0xed, 0x5f, 0x01}};

// 日本語のキーボードとしてのプロファイル
// {4265531A-918E-41A8-8660-FA28E96CA0B5}
inline constexpr GUID GUID_Profile = {0x4265531a, 0x918e, 0x41a8, {0x86, 0x60, 0xfa, 0x28, 0xe9, 0x6c, 0xa0, 0xb5}};

inline constexpr LANGID kLangId = MAKELANGID(LANG_JAPANESE, SUBLANG_JAPANESE_JAPAN);
inline constexpr wchar_t kDisplayName[] = L"Nextype";

extern HINSTANCE g_module;

// ---- stub (MeltypeTip.dll) と impl (MeltypeTipImpl.dll) の ABI ----
// プロセスに残った古い stub が、新しい impl をロードする。
// stub は、impl の MeltypeTipAbi が自分の kStubImplAbi と一致したときだけ MeltypeTipCreate を呼ぶ。一致しなければ、プロセスを再起動するまで、そのプロセスの impl は差し替わらない

// MeltypeTipCreateFn・kStubImplStale を変更したら上げる
inline constexpr UINT kStubImplAbi = 1;

// impl がエクスポートする関数 MeltypeTipAbi。impl の kStubImplAbi を返す。どの版の stub からも呼ぶので、シグネチャを変更しない
using MeltypeTipAbiFn = UINT(STDAPICALLTYPE*)();

// impl がエクスポートする関数 MeltypeTipCreate。stub: kStubImplStale の送信先のウィンドウ
using MeltypeTipCreateFn = HRESULT(STDAPICALLTYPE*)(HWND stub, ITfTextInputProcessorEx** service);

// impl が stub のウィンドウに PostMessage する: Meltype.exe が {"stale":true} を返した
inline constexpr UINT kStubImplStale = WM_APP + 1;

// デバッグ用のログ (%LOCALAPPDATA%\Meltype\tip.log、MELTYPE_TIP_LOG=1 のときだけ)
void TipLog(const wchar_t* format, ...);

}  // namespace meltype
