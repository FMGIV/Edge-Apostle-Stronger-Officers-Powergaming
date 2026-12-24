# Woods（林地）

《密教模拟器》(Cultist Simulator) 的画面氛围滤镜模组：**边缘压暗（vignette）** 与 **多层雾（fog）**。
不需要 BepInEx，装上即用；效果由配方 JSON 驱动，按存档保存。

---

## 一、安装

1. 关闭游戏。
2. 把 `Woods` 文件夹放进：

   ```
   %USERPROFILE%\AppData\LocalLow\Weather Factory\Cultist Simulator\mods\
   ```

   层级应为 `...\mods\Woods\dll\JungleStudy.dll`。
3. 启动游戏 → 模组列表启用 **Woods**。
4. 日志确认（`Player.log` 搜 `[Woods]`）：

   ```
   [Woods] initialising (mod=Woods)
   [Woods] hooked RecipeCompletionEffectCommand.Execute
   [Woods] ready: N vignette / M fog recipe(s) armed
   ```

> 注意：模组名 `Woods` 与 DLL 内的入口类名是**硬绑定**（游戏按「显示名去非字母数字」找类）。
> 改 `synopsis.json` 的 `name` 时必须同步改 `src/Entry.cs` 里的类名，否则加载后找不到入口。

---

## 二、用法

两个键都直接写在配方里，配方完成时生效。

### 边缘压暗 `vignette`

```jsonc
"vignette": 0.6
"vignette": {"strength":0.7, "radius":0.7, "softness":0.35, "color":[0.05,0.02,0.02]}
"vignette": 0
```

| 字段 | 含义 | 范围 | 默认 |
|---|---|---|---|
| `strength` | 强度 | 0～1 | 0.6 |
| `radius` | 压边从边缘往内吃多深 | 0.05～1.4 | 0.85 |
| `softness` | 柔边宽度 | 0.02～1 | 0.4 |
| `color` | 颜色 `[r,g,b]`，0～1 或 0～255 | — | 黑 |

### 雾气 `fog`

```jsonc
"fog": 0.6
"fog": {"strength":0.65, "color":[0.8,0.85,0.9], "layers":3, "speed":1, "scale":1.5,
        "stretch":6, "direction":[160,200]}
"fog": 0
```

| 字段 | 含义 | 范围 | 默认 |
|---|---|---|---|
| `strength` | 浓度 | 0～1 | 0.6 |
| `color` | 雾色 | 0～1 或 0～255 | 冷灰白 |
| `layers` | 视差层数 | 1～4 | 3 |
| `speed` | 漂移速度，可做狂风 | 0～100 | 1 |
| `scale` | 雾团尺度 | 0.5～4 | 1.5 |
| `stretch` | 沿风向拉丝 | 1～20 | 1 |
| `direction` | 风向：数字固定，`[min,max]` 每次触发随机 | 0～360 | 各层交叉 |

**立体感**来自多层视差：各层共用一张可平铺噪声贴图，速度比 `1 : 0.55 : 0.3 : 0.18`、方向交叉，近层快远层慢。

---

## 三、持久化与生效范围

- **按存档保存**：状态存在 `<mods>\Woods\saves\<存档文件名>.json`，不写入游戏存档本体；同一存档内不覆盖就一直保留，换档互不影响
- **新游戏 / 新职业自动清空**，没有记录过的存档是干净画面
- **仅牌桌场景绘制**：主菜单、读档界面、其他世界与书籍界面都不压
- 绘制顺序：先雾、后暗角

参考 `examples\` 下的示例文件（**只是文档**，id 是占位符，别原样丢进 `content\`）。

### 玻璃结霜 `frost`

```jsonc
"frost": 0.7
"frost": 0
"frost": {"strength":0.7, "background":0.5, "coverage":0.45, "color":[0.85,0.93,1.0], "softness":0.5, "creep":0.3}
```

| 字段 | 含义 | 范围 | 默认 |
|---|---|---|---|
| `strength` | 霜浓度 | 0～1 | 0.7 |
| `coverage` | 从边缘往内吃多深，越大整屏越白 | 0.05～1.2 | 0.45 |
| `color` | 霜色（0～1 或 0～255） | — | 冷白 `0.85,0.93,1.0` |
| `softness` | 霜纹边缘柔化 | 0.05～1 | 0.5 |
| `creep` | 蔓延/呼吸速度，0 = 静止 | 0～1 | 0.3 |
| `background` | 底层大图（`images\frost.png`）的浓度倍率 | 0～1 | 0.5 |
| `count` | 雪花数量（用于拼贴） | 10～400 | 140 |
| `size` | 单朵雪花大小，相对屏幕高度；数字或 `[min,max]` | 0.005～0.4 | `[0.02,0.07]` |
| `edgeBias` | 边缘偏向，0 = 均匀铺满，1 = 全挤边缘 | 0～1 | 0.65 |

**素材（都放 `mods\Woods\images\`，可以同时使用）**

| 文件 | 作用 | 控制它的字段 |
|---|---|---|
| `frost.png` | 整张霜纹大图（如 1920×1080，中心透明、四周结霜），铺在最底层 | `background`（浓度倍率，默认 0.5） |
| `snowflake.png` | 单朵雪花（透明底、居中），随机缩放/旋转/摆位拼成霜花，叠在大图之上 | `strength`（总浓度） |

- 两张都放 → **大图打底 + 雪花叠加**
- 只放 `snowflake.png` → 只有拼贴
- 只放 `frost.png` → 只有大图
- 都不放 → 运行时程序生成霜晶纹理

拼贴图案**每次启动游戏随机一次**，本次运行内固定（重启换新花样），不写入存档。

参考 `examples\frost_example.json`。

### 镜头光晕 `flare`

模拟 AE「Optical Flares」那种镜头面对强光源时的发光：光核 + 柔光晕 + 水平拉丝 + 沿光轴的一串鬼影，另有彩虹映射光与六边形映射光两个可选层。

```jsonc
"flare": 1.0
"flare": 0
"flare": {
  "position":   [0.72, 0.28],
  "color":      [1.0, 0.88, 0.62],
  "brightness": 1.2,
  "size":       0.45,
  "streak":     0.7,
  "ghosts":     5,
  "softness":   0.55,
  "flicker":    0.3,
  "rainbow":    true,
  "hexagon":    true
}
```

| 字段 | 含义 | 范围 | 默认 |
|---|---|---|---|
| `position` | 屏幕归一化坐标，**原点左上** | 0～1 | `[0.72, 0.28]` |
| `color` | 光的颜色（0～1 或 0～255） | — | 暖白 |
| `brightness` | 亮度 | 0～3 | 1.0 |
| `size` | 光斑大小，相对屏幕高度 | 0.05～2.0 | 0.5 |
| `streak` | 水平拉丝强度 | 0～1 | 0.5 |
| `ghosts` | 沿光轴的鬼影数量 | 0～8 | 4 |
| `softness` | 光晕/光斑柔化程度 | 0.05～1 | 0.5 |
| `flicker` | 呼吸/闪烁幅度 | 0～1 | 0.25 |
| `rainbow` | 彩虹映射光环开关 | true/false | true |
| `hexagon` | 六边形映射光斑开关 | true/false | true |

**绘制顺序**：雾 → 霜 → 暗角 → **光晕**（光晕最上层，不会被压暗）。

参考 `examples\flare_example.json`。

### 深海 / 洪水 `sea`

整屏「泡在深水里」的氛围：深蓝水体 + 浑浊 + 水纹波动 + 侧向光柱 + 边缘压暗 + 水下颗粒。

```jsonc
"sea": 0.8
"sea": 0
"sea": {
  "strength": 0.85,
  "color": [0.06, 0.18, 0.32],
  "ripples": 0.6,
  "speed": 0.4,
  "murky": 0.55,
  "rays": 0.65,
  "rayAngle": 22,
  "depth": 0.55,
  "wobble": 0.18,
  "grain": 0.3
}
```

| 字段 | 含义 | 范围 | 默认 |
|---|---|---|---|
| `strength` | 水体整体浓度 | 0～1 | 0.8 |
| `color` | 水色（0～1 或 0～255） | — | 深蓝 `0.06,0.18,0.32` |
| `ripples` | 水纹强度 | 0～1 | 0.6 |
| `speed` | 水流快慢 | 0～2 | 0.4 |
| `murky` | 浑浊度 | 0～1 | 0.5 |
| `rays` | 侧向光柱强度，0 = 关闭 | 0～1 | 0.6 |
| `rayAngle` | 光柱入射角（度，正值向右倾） | -80～80 | 20 |
| `depth` | 压抑感（四周与底部压暗） | 0～1 | 0.5 |
| `wobble` | 隔水观看的微晃 | 0～1 | 0.15 |
| `grain` | 水下颗粒 | 0～1 | 0.3 |

渲染顺序：雾 → 霜 → 暗角 → **海水** → 光晕（光晕代表穿透水面的阳光）。

参考 `examples\sea_example.json`。

### 隔玻璃观看 `glass`

在镜头前加一层玻璃（不含窗框）：轻微色偏 + 边缘反光 + 灰尘污渍 + 边缘厚度（折射感）。

```jsonc
"glass": 0.6
"glass": 0
"glass": {
  "strength": 0.6,
  "color": [0.74, 0.86, 0.82],
  "reflection": 0.4,
  "dirt": 0.35,
  "refraction": 0.25
}
```

| 字段 | 含义 | 范围 | 默认 |
|---|---|---|---|
| `strength` | 玻璃整体浓度 | 0～1 | 0.6 |
| `color` | 玻璃色（微偏青绿，0～1 或 0～255） | — | `0.74,0.86,0.82` |
| `reflection` | 边缘斜向反光强度 | 0～1 | 0.4 |
| `dirt` | 灰尘与污渍 | 0～1 | 0.35 |
| `refraction` | 边缘厚度/折射感 | 0～1 | 0.25 |
| `blocks` | 白色块状反光（模拟映出的窗框/墙面亮部，遮挡内部） | 0～1 | 0.45 |
| `parallax` | 视差灵敏度：相机每移动 1 单位，反光偏移多少屏幕比例；0 = 不动 | 0～0.5 | 0.02 |
| `blockCount` | 反光块数量 | 0～80 | 14 |
| `blockAngle` | 反光块倾角（度） | -90～90 | 0 |
| `blockWidth` | 反光块长度，数字或 `[min,max]`（占画面宽度比） | 0.005～1 | `[0.05,0.21]` |
| `blockHeight` | 反光块粗细，数字或 `[min,max]`（占画面高度比） | 0.005～1 | `[0.04,0.14]` |
| `blockShape` | 形状：`rect` 硬边矩形 / `round` 圆角椭圆 | — | `rect` |

绘制顺序：雾 → 霜 → 暗角 → 海水 → 光晕 → **玻璃**（玻璃是镜头前最后一层，连光晕都在它后面）。

参考 `examples\glass_example.json`。


### 镜头抖动 `playshake`

配方完成时让镜头（找不到相机时退回根 Canvas）短暂抖动一次。

```jsonc
"playshake": true               // 默认 [8, 8, 0, 0.6]
"playshake": [10, 10, 0, 0.6]   // [x, y, z, 时长秒]
"playshake": false              // 明确关闭
```

| 写法 | 含义 |
|---|---|
| `true` / `false` | 默认抖动 / 关闭 |
| `[x, y]` | 位移，z = 0，时长 0.6 秒 |
| `[x, y, z]` | 位移 + 缩放脉冲，时长 0.6 秒 |
| `[x, y, z, p]` | 同上，时长 p 秒（0.05～10） |

`x` / `y` 钳制 ±400，`z` 钳制 ±0.5，衰减按 p 归一化（开头最猛、末尾归零）。

参考 `examples\playshake_example.json`。

### 音效 `playsound`

```jsonc
"playsound": "cannon.ogg"                          // 单发
"playsound": ["cannon1.ogg", "cannon2.ogg"]        // 随机挑一个，单发
"playsound": {                                      // 连发（炮击）
  "files": ["cannon1.ogg", "cannon2.ogg"],
  "duration": 6.0,
  "volume": [0.5, 0.9],
  "interval": [0.15, 0.4]
}
```

| 字段 | 含义 | 范围 | 默认 |
|---|---|---|---|
| `files` / `file` | 音频文件名 | 相对 `audio\` | 必填 |
| `duration` | 连发总时长；写了才连发 | 0.05～60 秒 | 不写 = 播一次 |
| `volume` | 音量，数字或 `[min,max]` | 0～1 | 1 |
| `interval` | 两声间隔，数字或 `[min,max]` | 0.05～5 秒 | 0.3 |
| `shake` | 每发音效联动镜头抖动 | `true` / `[x,y,z,p]` / `"volume"` / `{vector,byVolume}` | 不写 = 不抖 |
| `pulse` | 每发音效触发一次瞬态泛色（见下） | 同 `playpulse` | 不写 = 不闪 |

音频文件放在**任意模组**的 `audio\` 目录下（支持子目录）。支持 `.wav` / `.ogg` / `.mp3` / `.aiff`。
连发时每发独立随机文件与音量；离开牌桌立即停止；不写存档。

参考 `examples\playsound_example.json`。

### 瞬态泛色 `playpulse`

配方完成时画面四周**闪一次**然后自动淡出（屏幕闪红就用这个）。

```jsonc
"playpulse": true                                   // 默认暗红 strength 0.85 / 0.4 秒
"playpulse": "red"
"playpulse": "black"
"playpulse": {"color":[0.55,0.05,0.05], "strength":0.85, "duration":0.4}
```

参数与 `playsound` 里的 `pulse` 一致（那个是每发音效触发，这个是配方完成触发一次）。
瞬态、不写存档；离开牌桌自动归零。

参考 `examples\playpulse_example.json`。
### 飞机影子 `planes`

灰色半透明剪影从画面外飞入、穿过镜头、再飞出。贴图放到 **`mods\Woods\images\plane.png`**（透明底 PNG，机头朝右）。

```jsonc
"planes": true                                    // 默认 5 架
"planes": {"count":6, "duration":8, "size":0.35, "speed":5, "angle":180, "spread":25, "opacity":0.45}
```

| 字段 | 含义 | 范围 | 默认 |
|---|---|---|---|
| `image` | 剪影文件名（相对 `images\`） | — | `plane.png` |
| `count` | 影子架数 | 0～60 | 5 |
| `duration` | 整段演出时长（秒），期间随机放飞 | 0.05～120 | 6 |
| `size` | 单个影子高度（占屏幕高度比） | 0.02～3 | 0.35 |
| `speed` | 飞过整屏所需秒数（越小越快） | 0.3～60 | 5 |
| `angle` | 航向（度，0=向右，90=向下） | — | 不写 = 每架随机 |
| `spread` | 随机航向的散布范围（±度） | 0～180 | 25 |
| `opacity` | 半透明浓度 | 0～1 | 0.45 |
| `interval` | 相邻两架的间隔范围，数字或 `[min,max]` | 0.02～20 | `[0.2, 1.2]` |
| `color` | 剪影颜色 `[r,g,b]` | — | `[0.14,0.14,0.16]` |

也可以写在 `playsound` 里，让飞机在音效播放期间飞过：

```jsonc
"playsound": {
  "files": ["bomber.ogg"], "duration": 6,
  "planes": {"count": 5, "size": 0.4, "speed": 4}
}
```

（`playsound` 里的 `planes` 若没写 `duration`，默认覆盖整段音效时长。）

绘制顺序：雾 → 霜 → 暗角 → 海水 → 光晕 → 玻璃 → **飞机影子** → 瞬态泛色；离开牌桌自动清空。

参考 `examples\planes_example.json`。
### 卡牌不褪色 `nofade`（写在卡牌上）

在 **element（卡牌）定义**上写 `"nofade": true`，这张卡处于倒计时时卡面色调**不会被压暗**；倒计时数字与图标照常显示。

```json
{
  "elements": [
    {
      "id": "my.card",
      "nofade": true
    }
  ]
}
```

| 写法 | 含义 |
|---|---|
| `"nofade": true` | 开启：倒计时期间卡面保持明亮 |
| `"nofade": false` / 不写 | 默认：按游戏原样随倒计时变暗 |

行为要点：

- 是**每张卡各自的开关**，只影响标记过的元素；其它卡不受影响
- 只覆盖「卡面美术被按剩余寿命压暗」这一步；倒计时文本、图标与卡牌寿命本身不变
- 贴在 `CardManifestation.UpdateTimerVisuals` 上，游戏版本升级导致方法签名变化时自动失效（日志会提示）
- 扫描范围：所有模组 content 下的 JSON（忽略 `examples\` 与 `saves\`）

参考 `examples\nofade_example.json`。
### 单张卡牌改名（`rename.txt` + 输入框）

在配方运行期间，于某个卡槽右侧显示一个名字输入框；配方完成时**只给该卡槽里的那一张卡**改名（写进这张卡独有的 `Illuminations["csx.name"]`），触发卡和其它同 id 卡不受影响。

配置：模组根目录 `rename.txt`

```
# 显示输入框的配方 id
recipe=abandon.nameplate.end
# 被改名的卡所在槽位 id
slot=needsfriend
```

默认值就是上面这两个（`abandon.nameplate.end` / `needsfriend`），不写本文件也能用。

行为：

- 当某个动词（Situation）的当前配方是 `recipe` 时，在 `slot` 卡槽右侧生成一个输入框（TMP_InputField，最多 24 字）
- 配方完成时读取输入框内容：非空 → 把 `csx.name` 写到该卡槽所有卡牌上并刷新显示；空 → 不改名
- 名字随存档保存（`Illuminations` 是 `[Encaust]`）
- 改名只影响 `ElementStack.Label` 的显示：卡面文字、通知、日志都会显示新名字
- 名字会自动显示在卡面；同 id 的其它卡不受影响
- 每次配方完成后输入框销毁；新一次配方重新出现

日志：

```
[Woods] rename: name box shown next to slot 'needsfriend'
[Woods] rename: '新名字' applied to 1 card(s) in slot 'needsfriend' (trigger card untouched)
```
### 拿起卡牌时减速（选项 → 视效）

"选项 → 视效" 里有两个滑块（模组 content/settings 提供，值存在 config.ini，全局生效）：

| 设置项 | 含义 |
|---|---|
| 拿起卡牌时时间变慢 | 0 = 关闭，1 = 开启 |
| 拿起卡牌时的倍率 | 0.1× ～ 1.0×（默认 0.5×） |

开启后：玩家**拖着一张卡牌**时，游戏内时间流逝固定为设置里选的倍率——无视当前选的 1×/2×/4×/6× 倍速；
**暂停保持不变**（按了暂停再拿卡，时间仍然不走）；松开卡牌立刻恢复原先倍速。只认元素卡（ElementStack）。

日志：

```
[Woods] dragslow: enabled=True (from settings)
[Woods] dragslow: multiplier=0.5 (from settings)
[Woods] dragslow: holding card = True (enabled=True, multiplier=0.5)
```
