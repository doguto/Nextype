// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Meltype Contributors
//
// stub (NextypeTip.dll) が TSF に渡すテキストサービス。impl (NextypeTipImpl.dll) の TextService に委譲し、impl を差し替える。

#pragma once

#include "Globals.h"

namespace nextype {

HRESULT CreateStubService(REFIID riid, void** ppv);

}  // namespace nextype
