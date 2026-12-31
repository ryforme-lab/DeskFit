# Changelog / 更新履歴

## v1.6.1

- The minimap and Alt-drag now check whether both windows fit before swapping. If an app expands beyond its new slot after the move, DeskFit tries to restore both windows.
- ミニマップとAltドラッグでの交換前に、両方の窓が相手の枠に収まるか確認します。移動後に窓が枠からはみ出した場合は、両方の窓を元の配置に戻します。
- The minimap’s **─** button now checks the layout of the remaining windows, so you can minimize a window even when the full set cannot fit side by side.
- ミニマップの **─** を押すと、最小化する窓を除いて配置を計算します。すべての窓を並べるスペースがない場合も、残りの窓が収まれば最小化できます。
- Title-bar button searches now limit both elapsed time and the number of hit tests. If a child window stops responding, DeskFit pauses further checks for that window group.
- タイトルバーのボタン位置を探す時間と問い合わせ回数に上限を設けました。子ウィンドウが応答しない場合も、その窓への問い合わせを一時停止します。

## v1.6

- Added **Arrange** to the minimap. Hover over it to preview a layout for the active window’s monitor, then click to edit it. You can mark windows for minimization or keep them in place before applying, and one Undo restores the whole group.
- ミニマップに「自動整理」を追加しました。マウスを合わせると、操作中の窓があるモニターの配置案が表示され、クリックすると編集できます。確定する前に、最小化する窓や今の位置に残す窓を選べます。確定後は「元に戻す」でまとめて復元できます。
- Added a **─** button to each window on the minimap. Use it to minimize a window and lay out the ones that remain.
- ミニマップの各窓に「─」ボタンを追加しました。その窓を最小化し、残りの窓を並べ直せます。
- Maximized windows now appear on the minimap, and you can swap them with other windows.
- 最大化した窓もミニマップに表示し、ほかの窓と入れ替えられるようにしました。
- Reduced unnecessary gaps at the bottom of the screen for windows that can be resized from inside their bottom edge.
- 下端の内側をつかんでサイズ変更できる窓では、画面の下に余分なすき間を空けないようにしました。
- Fixed the title-bar button and drag placement no longer responding after Windows drops DeskFit’s mouse hook. DeskFit now detects this and recovers automatically.
- Windowsがマウスの監視を解除したあと、タイトルバーのボタンやドラッグでの配置が反応しなくなる問題を修正しました。解除を検知して自動で復旧します。
- After a window is slow to respond, DeskFit now briefly stops querying it so that it doesn’t hold up mouse input.
- 応答の遅い窓があるときは、その窓への問い合わせを短い間止め、マウス操作への影響を抑えるようにしました。

## v1.5

- DeskFit now follows the Windows display language. It uses Japanese for Japanese Windows and English otherwise. Pick **Auto / 自動**, **日本語** or **English** in Settings and save to switch without restarting. Existing placement and shortcut preferences carry over.
- Windowsの表示言語が日本語なら日本語、それ以外なら英語で起動します。設定の「Language / 言語」で自動・日本語・英語を選んで保存すると、再起動せずに切り替えられます。以前の配置設定とキー割り当ても引き継ぎます。
- Fixed the title-bar button not appearing on windows with a standard title bar on 100% displays.
- 表示倍率100%の画面で、標準的なタイトルバーの窓にボタンが表示されない問題を修正しました。
- Fixed windows placed against the outer edge of the desktop having no left or right resize grip. DeskFit now leaves the same narrow margin there as it does above the taskbar.
- デスクトップの外周に接して配置した窓の左右がつかめない問題を修正しました。タスクバーの上と同じ幅のすき間を空けます。
- Pointing at an edge that a neighbor will follow now shows a small hint next to the pointer, including which key resizes only that window (Shift by default). Turn it off in Settings.
- 隣の窓が連動する境界にカーソルを合わせると、その窓だけを動かすキー（初期設定はShift）を含むヒントをカーソルのそばに表示します。設定でオフにできます。

- When the only window behind the drop is maximized, DeskFit keeps the size of the moved window unless it needs to fit on screen. Scroll during the drag to choose a half or the full work area.
- 移動先に最大化した窓しかないときは、はみ出さない範囲で移動した窓のサイズを維持します。ドラッグ中にホイールを回すと、半分や作業領域いっぱいの配置も選べます。

## Earlier versions / これまでの変更

| Version | English | 日本語 |
| --- | --- | --- |
| [v1.4.2](https://github.com/ryforme-lab/DeskFit/tree/v1.4.2) | Fixed title-bar button detection in File Explorer and other apps with custom title bars. | エクスプローラーなどでタイトルバーのボタンが表示されない問題を修正しました。 |
| [v1.4.1](https://github.com/ryforme-lab/DeskFit/tree/v1.4.1) | Added a frosted-glass minimap that adjusts to the background. | 背景の明るさに合わせて変わるグラス風ミニマップに変更しました。 |
| [v1.4](https://github.com/ryforme-lab/DeskFit/tree/v1.4) | Added the minimap. Open it with the title-bar button or by holding the right mouse button. | タイトルバーのボタンや右ボタンの長押しで開くミニマップを追加しました。 |
| [v1.3.1](https://github.com/ryforme-lab/DeskFit/tree/v1.3.1) | Kept the bottom resize border above the taskbar on high-DPI displays. | 高DPI画面で窓の下端のサイズ変更枠がタスクバーに隠れる問題を修正しました。 |
| [v1.3](https://github.com/ryforme-lab/DeskFit/tree/v1.3) | Added shared-edge resizing, optional gap filling and adjustable spacing. | 隣接する窓の連動リサイズ、隙間の補完、余白の設定を追加しました。 |
| [v1.2](https://github.com/ryforme-lab/DeskFit/tree/v1.2) | Added Undo, mouse-wheel selection, window swapping, settings and launch at sign-in. | 元に戻す、ホイールでの候補選択、窓の交換、設定画面、自動起動を追加しました。 |
| [v1.1](https://github.com/ryforme-lab/DeskFit/tree/v1.1) | Added same-display placement with Ctrl, drag previews and support for detached browser tabs. | Ctrlでの同一画面内の配置、ドラッグ中のプレビュー、ブラウザから切り離したタブに対応しました。 |
| [v1.0](https://github.com/ryforme-lab/DeskFit/tree/v1.0) | Drag a window to another display to fit the available space. | モニターをまたいで窓を移動すると空きに合わせて配置する機能を実装しました。 |
