---
created_at: "2026-12-10T20:14:38+09:00"
updated_at: "2026-12-10T20:42:33+09:00"
category: report
tags: [udon, canvas, input, vrchat]
status: completed
experiment_id: T431
---

# Canvas の長押し入力トレース

同じ操作から Canvas のポインターイベントと Udon の `InputUse` がどの順に届くか、受信フレームがずれるかを確認する。
シーンは [CanvasPressTraceExperiment.unity](../../Assets/App/World/Scenes/CanvasPressTraceExperiment.unity)。
準備に使用したバージョンは Unity 2022.3.22f1、VRChat Worlds SDK 3.10.6（UdonSharp 同梱）。

## 実機での操作

1. シーンを開いて VRChat SDK の `Build & Test` で起動する。
2. VRChat のメニューを閉じ、正面の **Press / Hold** に照準を合わせて短く押して離す。次に同じ場所で約1秒押して離す。Desktop は左クリック、VR は Use に割り当てたトリガーを使う。VR では左右の手を片方ずつ試す。
3. 対照として、照準をパネルの外に向けて同じ操作をする。続けて、パッド上で押してから照準を外し、離したときのイベントを確認する。
4. 結果を保存するときは、実行モード（Desktop / VR）、使用した手、操作条件、クライアント版と該当ログ行を控える。ワールド内では最新16件、プレイヤーログでは `[CanvasPressTrace]` で検索できる。

## 記録の読み方

| 列 | 意味 |
| --- | --- |
| Sequence | 受信した順に加算する連番。同じフレーム内でも順序が分かる |
| Frame | 受信時の `Time.frameCount` |
| Time (s) | 受信時の `Time.realtimeSinceStartupAsDouble` を小数3桁で表示 |
| Event | `PointerDown`、`PointerUp`、`InputUse Down`、`InputUse Up` のいずれか |
| Hand | `InputUse` の SDK イベント引数にある手。Desktop のマウスは SDK 上で `RIGHT`。Pointer 系は `-` |

同じ操作の押下同士・解放同士で `Pointer の Frame - InputUse の Frame` を取る。0 なら同一フレーム、正なら Pointer が後、負なら Pointer が先。0 の場合は連番で順序を読む。
押下から解放までの時間は同じ経路の `Time (s)` の差で見る。対応するイベントが来なければ欠落として記録する。
この値は各コールバックで観測した時刻。物理ボタンの押下時刻は取得していない。

Canvas は `VRCUiShape` を使う。パッドの `EventTrigger` が `UdonBehaviour.SendCustomEvent` で Pointer 系を渡し、同じ UdonBehaviour がローカルの `InputUse(bool, UdonInputEventArgs)` を直接受け取る。

- [VRChat SDK の Canvas 設定](https://creators.vrchat.com/worlds/components/vrc_uishape/)
- [Udon Input Events](https://creators.vrchat.com/worlds/udon/input-events/)
- [UI Events の許可リスト](https://creators.vrchat.com/worlds/udon/ui-events/)

## 準備段階の確認

- C# と UdonSharp のコンパイルに成功した。Editor を起動し直し、保存済みシーンのスポーン、Canvas、ポインターの接続先、表示先、シリアライズ済み Udon プログラムのイベントを確認した。
- Editor の Play Mode で、uGUI のイベントと `UdonManager` の Use 入力をテストから送った。押下側の2件と解放側の2件がそれぞれ同一フレームで記録され、テストで設けた3フレーム差が表示に反映された。18件送信時に、表示が直近16件に更新されることも確認した。
- 準備時の検証範囲は Editor まで。以下のクライアント側の結果は、準備後に利用者が取得した画像をもとに記録した。

## ClientSim と VRChat クライアントの観測結果

提供された画像で、`InputUse Down`／`Up` と Pointer 系の両方が揃う操作を比較した。矢印は連番順。`InputUse` の手を表に記載した。

| 実行環境 | 手 | 押下のフレームと順序 | 解放のフレームと順序 | ログ連番 |
| --- | --- | --- | --- | --- |
| ClientSim | RIGHT | F358 で PointerDown ×3 → InputUse Down | F534 で PointerUp ×3 → InputUse Up | #3–#10 |
| VRChat Desktop | RIGHT | F11170 InputUse Down → F11171 PointerDown | F11353 InputUse Up → F11354 PointerUp | #35–#38 |
| VRChat Desktop | RIGHT | F11838 InputUse Down → F11839 PointerDown | F11962 InputUse Up → F11963 PointerUp | #39–#42 |
| VRChat VR | RIGHT | F12434 InputUse Down → F12435 PointerDown | F12609 InputUse Up → F12610 PointerUp | #5–#8 |
| VRChat VR | LEFT | F12845 InputUse Down → F12846 PointerDown | F12914 InputUse Up → F12915 PointerUp | #11–#14 |

VRChat クライアントの画像で両方が揃う4操作は、押下・解放ともに `InputUse` が1フレーム先で、Pointer 系は各1回だった。
3環境すべてに `InputUse` だけの操作も写っている。各操作の照準位置、クライアント版、VR コントローラー機種は画像からは確認できない。

ClientSim の3重通知は、導入済み SDK と uGUI の実装で説明できる。uGUI は左・右・中ボタン（0・1・2）の状態を個別に問い合わせる。ClientSim の `ClientSimBaseInput.GetMouseButtonDown/Up(int button)` は `button` を参照せず、最後に使われた手の Use 状態を各問い合わせに返す。パッドの `EventTrigger` はボタン種別で絞らず通知するため、今回の各3回と整合する。画像のログはボタン種別を記録していないため、各通知への割り当ては未確認。

Shop の長押し判定で同じフレームの `InputUse` だけを `PointerDown` に対応づけると、今回の実機サンプルでは押下の対応が取れない。`PointerDown` の時点で直前に記録した手別の Use 押下状態を参照できれば、この順序を扱える。左右同時押しや、照準を外してから離した場合の対応は、この記録では判定できない。
