# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 Meltype Contributors
#
# lockedPkgs は flake.lock の nixpkgs (overlay を当てていないもの)。
# mozc-server・llama-server は Core が別のプロセスで起動するので、利用者の pkgs と ABI を揃えなくていい。
# lockedPkgs でビルドすると、利用者の derivation が CI (.github/workflows/nix.yml) と同じになり、Cachix の nextype から取れる
{ lockedPkgs }:
final: prev:
let
  inherit (final) lib;
in
{
  nextypePackages = lib.makeScope final.newScope (self: {
    nextypeVersion =
      let
        m = builtins.match ".*<Version>([^<]+)</Version>.*" (
          builtins.readFile ../src/Directory.Build.props
        );
      in
      if m == null then throw "src/Directory.Build.props に <Version> がありません" else builtins.head m;

    # native/zenzai/zenzai.env の KEY=VALUE。ハッシュは 16 進なので、使うところで SRI にする
    zenzaiEnv = lib.pipe ../native/zenzai/zenzai.env [
      builtins.readFile
      (lib.splitString "\n")
      (map (builtins.match "([A-Z0-9_]+)=(.*)"))
      (lib.filter (m: m != null))
      (map (m: lib.nameValuePair (builtins.elemAt m 0) (builtins.elemAt m 1)))
      builtins.listToAttrs
    ];

    nextype-core = self.callPackage ./nextype-core/package.nix { };
    nextype-settings = self.callPackage ./nextype-settings/package.nix { };
    mozc-server = lockedPkgs.callPackage ./mozc-server/package.nix { };
    llama-server = lockedPkgs.callPackage ./llama-server/package.nix { inherit (self) zenzaiEnv; };
    zenz-model = self.callPackage ./zenz-model/package.nix { };
    nextype = self.callPackage ./nextype/package.nix { };
    fcitx5-nextype = self.callPackage ./fcitx5-nextype/package.nix { };
  });

  inherit (final.nextypePackages) fcitx5-nextype;
  ibus-engines = prev.ibus-engines // {
    nextype = final.nextypePackages.nextype;
  };
}
