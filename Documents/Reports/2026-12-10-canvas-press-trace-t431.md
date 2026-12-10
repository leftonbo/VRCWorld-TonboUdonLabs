---
created_at: "2026-12-10T20:14:38+09:00"
updated_at: "2026-12-10T20:20:48+09:00"
category: report
tags: [udon, canvas, input, vrchat]
status: planned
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
- VRChat 実機での照準と入力、イベントの到着順・フレーム差は未計測。ワールドのビルド、Build & Test、アップロードは未実施。
