// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Meltype Contributors
//
// Meltype のソースの名前と ID を Nextype に変える。tools/sync-upstream.sh が、本家の変更を取り込む前に本家のソースにかける
// (かけずに取り込むと、ほとんどのファイルが衝突する)。
//   node tools/rename-upstream.ts <git の作業ツリー>
import { execFileSync } from "node:child_process";
import {
  existsSync,
  mkdirSync,
  readFileSync,
  renameSync,
  writeFileSync,
} from "node:fs";
import { dirname, join } from "node:path";

const root = process.argv[2];
if (!root) throw new Error("作業ツリーの場所を渡してください");

// 中身を変えないもの: 本家の紹介・規約・サイト・bot と、語の辞書 (Meltype という語そのもの)、本家のリリースから取ってくる Mozc
const upstream =
  /^(README|CLA|CODE_OF_CONDUCT|CONTRIBUTING|SECURITY|THIRD-PARTY-NOTICES)\.md$|^LICENSE$|^(web|bots|Casks|docs\/release-notes|docs\/images|native\/mozc|dictionaries\/words)\/|^tools\/fetch-mozc\.ts$/;

// 変えない言葉。著作権の表示、本家の URL とサイト、native/mozc の中の名前、Meltype と共通のバックアップとプロファイルの形式
const keep =
  /Meltype Contributors|(?:meltype|yksr-melt)\/Meltype|meltype\.moe|meltype-bot|MELTYPE_(?:MOZC|WORDS|UT_DICTIONARY)\w*|make[-_]meltype[-_]dictionary|dictionary_meltype|meltype-(?:backup|profile)\b/;

// Windows が IME を見分ける ID。同じだと、Meltype と並べて入れられない
const ids: [string, string][] = [
  // IME (CLSID)
  ["417d801b-a9bd-4c26-bd16-356a825a6998", "41625c54-ce78-40d8-b935-d1198ced5f01"],
  // キーボードのプロファイル
  ["21f643f4-72d5-4946-bf70-0a126ab52d05", "4265531a-918e-41a8-8660-fa28e96ca0b5"],
  // 下線 (入力中)
  ["c8107d36-2806-4d8f-a183-fd0aeb8ed862", "ef34aa46-0900-4a1e-b653-e4a0d777e82b"],
  // 下線 (変換した文節)
  ["e17aa399-c5eb-42e6-be45-c44f0651f2e2", "ba6d78b9-63c8-43e9-b2c9-efe7b63dff2b"],
  // 下線 (選んでいる文節)
  ["cef94813-c47f-48c1-b4ef-d4582d5d4054", "67c378db-44ce-4ab7-8b08-8110dc396563"],
  // 候補ウィンドウ
  ["0ebef5fc-6c4d-49e1-ac64-9f16d8014a47", "a816d3fe-24b2-47d4-a92c-fa7a8f294c5e"],
];

const rename = (text: string) =>
  text
    .replaceAll("Meltype", "Nextype")
    .replaceAll("meltype", "nextype")
    .replaceAll("MELTYPE", "NEXTYPE");

// {0x417d801b, 0xa9bd, 0x4c26, {0xbd, 0x16, ...}}
const cStruct = (id: string) => {
  const [a, b, c, d = "", e = ""] = id.split("-");
  const bytes = (d + e).match(/../g)?.map((x) => `0x${x}`);
  return `{0x${a}, 0x${b}, 0x${c}, {${bytes?.join(", ")}}}`;
};
const forms = ids.flatMap(([from, to]) =>
  [
    (id: string) => id,
    (id: string) => id.toUpperCase(),
    (id: string) => id.replaceAll("-", "_"),
    cStruct,
  ].map((form) => [form(from), form(to)] as const),
);

// keep に当たる所だけを残して変える
const renameText = (text: string) =>
  text
    .split(new RegExp(`(${keep.source})`))
    .map((part, i) => (i % 2 ? part : rename(part)))
    .join("");

const files = execFileSync("git", ["-C", root, "ls-files", "-z"], {
  encoding: "utf8",
  maxBuffer: 1 << 26,
})
  .split("\0")
  // このファイルの対応表まで変えない
  .filter(
    (file) =>
      file &&
      file !== "tools/rename-upstream.ts" &&
      existsSync(join(root, file)),
  );

// 名前が変わるファイルとフォルダー。中身を変えないファイルの中でも、これを指す所は直す
const moved = new Map<string, string>();
for (const file of files) {
  if (upstream.test(file)) continue;
  const parts = file.split("/");
  for (const part of parts) {
    const renamed = renameText(part);
    // ふつうの文章の Meltype まで変えないように、ほかの字が付く名前だけ
    if (renamed !== part && !/^meltype$/i.test(part)) moved.set(part, renamed);
  }
}
const names = [...moved.keys()].sort((a, b) => b.length - a.length);
const movedName = new RegExp(
  `(?<![\\w.-])(?:${names.map((n) => n.replace(/[.\\]/g, "\\$&")).join("|")})(?![\\w-])`,
  "g",
);

for (const file of files) {
  const path = join(root, file);
  const bytes = readFileSync(path);
  if (!bytes.includes(0)) {
    const before = bytes.toString("utf8");
    let after = upstream.test(file)
      ? before.replace(movedName, (name) => moved.get(name) ?? name)
      : renameText(before);
    for (const [from, to] of forms) after = after.replaceAll(from, to);
    if (after !== before) writeFileSync(path, after);
  }
  const to = upstream.test(file)
    ? file
    : file.split("/").map(renameText).join("/");
  if (to !== file) {
    mkdirSync(dirname(join(root, to)), { recursive: true });
    renameSync(path, join(root, to));
  }
}
