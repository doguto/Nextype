#!/usr/bin/env bash
# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 Meltype Contributors
#
# 本家 (Meltype) の main を、今のブランチに取り込む。
# 本家のソースに tools/rename-upstream.ts をかけたコミットを作り、それをマージする。前に取り込んだ所から続くように、そのコミットを
# 前に作ったコミット (件名が "upstream: " で始まる) につなぐ。
set -euo pipefail
cd "$(git rev-parse --show-toplevel)"

git diff --quiet HEAD || { echo "先にコミットしてください" >&2; exit 1; }
previous=$(git log --format=%H --grep='^upstream: ' -1)
[ -n "$previous" ] || { echo "前に取り込んだコミットがありません" >&2; exit 1; }

git fetch https://github.com/meltype/Meltype main
new=$(git rev-parse FETCH_HEAD)
if [ "$new" = "$(git rev-parse "$previous^2")" ]; then
  echo "本家に新しい変更はありません"
  exit 0
fi

tree=$(mktemp -d)
trap 'git worktree remove --force "$tree"' EXIT
git worktree add --quiet --detach "$tree" "$new"
node tools/rename-upstream.ts "$tree"
git -C "$tree" add -A
commit=$(git commit-tree "$(git -C "$tree" write-tree)" -p "$previous" -p "$new" -m "upstream: $(git rev-parse --short "$new")")
git merge "$commit" -m "本家の変更を取り込む ($(git rev-parse --short "$new"))"
