// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Meltype Contributors

//! stub (C++) と共有する値。stub の native/tip/Globals.h と同じ値にする (別の言語なので、片方を変えたらもう片方も変える)。

use windows::Win32::UI::WindowsAndMessaging::WM_APP;
use windows::core::GUID;

/// テキストサービスの CLSID {41625C54-CE78-40D8-B935-D1198CED5F01}
pub const CLSID_TEXT_SERVICE: GUID = GUID::from_u128(0x41625c54_ce78_40d8_b935_d1198ced5f01);

/// stub と impl の ABI の版 (kStubImplAbi)。NextypeTipCreate のシグネチャ・STUB_IMPL_STALE を変えたら上げる
pub const STUB_IMPL_ABI: u32 = 1;

/// impl が stub のウィンドウに PostMessage する (kStubImplStale): Nextype.exe が {"stale":true} を返した
pub const STUB_IMPL_STALE: u32 = WM_APP + 1;
