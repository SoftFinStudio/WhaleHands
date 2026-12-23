<!-- SPDX-License-Identifier: LicenseRef-MITNC-1.0 -->
# 为书房脚本接入自己的素材

这里提供运行时代码和着色器。要运行完整书房，需自行建立 Unity 场景，绑定角色和动画，并提供下列资源。原场景、预制件、编辑器导入流水线和素材包不在仓库内。只验证手捕时可在空场景使用 `StudyHandPreview`。

下文脚本相对 `Game/Assets/ArPet/`，资源键相对 `Game/Assets/Resources/`。名称区分大小写，调用 `Resources.Load` 时省略扩展名。

## 1. 场景与房间

- 创建带 `WhaleStudy` 的控制对象。在 `Whale/Study/WhaleStudy.cs` 对照 `Start` 绑定 `cam`、`rig`、`sky`、`display`。场景需要相机与一个 AudioListener。把背景平面挂在相机前方，屏幕平面使用独立 Transform，朝向和缩放也会影响点击判定。
- `StudyTrain.cs` 的 `studyRoom`、`studyMonitor`、`railCar`、`railMonitor` 在常规 Inspector 中隐藏，可通过编辑器脚本赋值或移除 `HideInInspector` 后手动绑定。书房屏幕初始与 `display` 一致。可先不接列车，接入后让车厢初始隐藏。
- 两个房间在各自根节点下放置独立的 `Hour`、`Minute`、`Second`、`Record label` 和 `Needle`。车厢再加 `Swing loop 1` 到 `Swing loop 3`。用米制坐标，对照 `StudyRoomLife.cs` 的 `BindDeck` 及 `Home`、`Seat`、`StepPoint` 调整坐标、转轴和触碰区域。用自建网格和材质即可，不必复现原房间的几何与顶点色导入格式。

## 2. 角色与表情

角色对象需要 `Animator` 和 `Whale/WhaleRig.cs`。下图中每个 `*` 均需为左右侧分别替换为 `.L` 和 `.R`。同一行斜杠表示直接父子关系，逗号分隔同级节点。

```text
角色对象
├─ Face                          SkinnedMeshRenderer
├─ Tresses                       可选的头发网格
└─ Root
   ├─ Hem
   ├─ Tail.1 / Tail.2 / Tail.3 / Fluke
   ├─ Thigh* / Shin* / Foot*
   └─ Spine
      ├─ Upper* / Lower* / Hand*
      └─ Head
         ├─ Fringe, TempleLocks, Ear.L, Ear.R
         ├─ Locks / Ends
         └─ Star.0, Star.1, Star.2
```

将 `head`、`chest`、`footA/B`、`locksA/B`、`face` 分别绑定到头、脊柱、左右脚、左右卷发关节和面部渲染器。没有对应装饰时先补空节点。饭盆压发效果要求 `Tresses` 的蒙皮网格可读。

沿用 `WhaleCel.shader` 时，身体、脸、头发的 `_Kind` 依次为 0、1、2。指定 `_Silk` 和两张 3 列 × 4 行的表情图集 `_Eyes`、`_Flat`。表情索引 `_Mood` 从 0 到 11。若动画使用脸颊和下颌曲线，补 `CheekL`、`CheekR`、`Jaw` 三个形变目标或重绑曲线。

## 3. 动作

`WhaleRig.clips` 按索引读取。原约定为 0 走、2 小跑、4 冲刺、6 提起与下落、7 挣扎、8 落地。每一槽都要有有效的非 Legacy 动画，空缺槽可临时复用待机。第 6 槽同时需要 `trajectory`，按 60 帧/秒记录每帧的垂直和横向偏移。保留原采样时应覆盖第 186 帧。原地动画可先用等长零向量数组，核对 `WhaleStudy.HoldFrame` 和 `StudyCarry.cs`。

额外动作以独立 AnimationClip 放入 `StudyMotions/`。以 `StudyMotion.cs` 中 `InitMotion` 建立的代理骨架为准，绑定局部旋转，注意代理另有 `Root/Spine/Clavicle.L` 和 `.R`。片段名必须唯一。`ReadTake` 直接查字典，缺少名称会中断相应动作。可先用自建占位片段逐个替换。

```text
Accept Akimbo Bite Bow BraceFall Breath Celebrate ChairFeet ChangeWeight
Cheer ChestHit Conductor Dangle Daydream Delight Flail FloorDown FloorRest
FloorUp FoldSleeves Gather GetUp Groove Ground HeadHit Hello Hold InAir
Invite Keys Landing Laugh Lilt Look Nap Nod Nudge Offer Paddle Perch
PressUp Pride Reach Resting Rise Seated Shake Show Shrug Sip Sit SkipBeat
SoftLand Startled Swing Takeoff Tap TipBack Tug Twirl Uneasy Wake Wave
Weary Wilt WindowSit
```

## 4. 图标、音频和按需加载的道具

| 资源键 | 接入方式 |
| --- | --- |
| `WhaleStudy/SeaLetters` | 启动必需。将 4 列 × 5 行的 PNG 图集以 `SeaLetters.bytes` 导入为 TextAsset，左上角为第 0 格。见 `StudyInterface.cs`。 |
| `WhaleStudy/Record` | 给唱片机配置自有的循环 AudioClip，并设置 `recordBeatsPerMinute`。缺失会报告房间配置不完整。 |
| `WhaleVoice/` | 提示音使用 `lift`、`ok`、`dizzy`、`done`、`hello`、`want`、`curious`。可选对白音库 `Murmur` 需单声道 24 kHz、24 段各 4800 样本，支持 `GetData`。见 `StudyChatter.cs`。 |
| `WhaleFoley/` | 按 `StudySound.cs` 的 `StudyFoley` 枚举名导入音效。列车环境声另用 `RailRoll`。 |
| `WhaleStudy/StudyRice` | 仅用到米饭时需要。专用二进制 TextAsset，标识为 `0x31454352`，依次存放三档网格。每档有顶点数、索引数、每顶点 28 字节的位置、法线和四字节 UV 数据，以及 32 位索引。可改 `StudyRiceBasin.cs` 直接接三份自建 Mesh。 |
| `Journey/GreenhouseGeometry` | 泡泡棒和植物互动共用的专用几何包，含命名部件、顶点色、材质编号和折叠数据。查看 `Scripts/Journey/SummerRoom.cs` 的 `LoadMeshes`、`Glasshouse.cs` 的 `LoadFolds`、`StudyBubbles.cs` 的 `LoadStudyPack`。替换为自有网格时需保留部件键和变形逻辑。 |

若单独启用其他 Journey 场景，还需检查 `DeskProps.cs` 的 `Journey/RoomBodies` 及 `LoadMeshes` 对应的其他 `*Geometry`。这些分支另需自备 `Journey/Chinese1A`、`Journey/Math1A`、`StarDesk/School` 等贴图以及 `Journey/Garden`、`Journey/Wind`、`Journey/Rail` 中使用的音效。给普通模型文件改扩展名无法生成这些二进制包。未准备相应素材时，先在 `StudyPlay.cs` 等入口停用对应功能。
