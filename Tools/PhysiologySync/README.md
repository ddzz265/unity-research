# SereneNight_Test：Vernier USB 呼吸采集

目标工程：`D:\unityprogramme\SereneNight_Test`，Unity 6000.5.10f1。

## 如何开始

1. 把 **Vernier Go Direct Respiration Belt（GDX-RB）** 用支持数据传输的 USB 线接到这台 Windows 电脑。若使用的是旧式呼吸传感器加 LabQuest 接口，此适配器不适用，需另接其 SDK。启动前关闭会独占设备的 Graphical Analysis。
2. 戴好呼吸带，按厂家说明调整松紧。双击本交付文件夹里的 `启动呼吸采集.cmd`。显示 `USB GDX-RB` 和 `RAW CSV` 才表示真实设备已连接；若显示 `Found: none`，请检查型号、供电、USB 数据线与其他采集软件是否占用。
3. 打开上面的 Unity 工程，选择原有实验场景及实验组，点击 Play。无需给呼吸球挂脚本。控制器会自动创建独立的 **Breathing Acquisition** 子对象，监听 UDP 5006。
4. 自然呼吸，完成初始校准。正常情况下先需约 3 次时钟交换，再累计 10 秒变化中的呼吸数据；Inspector 中 `inhaleStatus=ready` 才可检测。`flat_signal` 表示校准幅度不足；`calibrating` 表示等待或重新校准。建议先做短试运行再正式开始实验。
5. D/E/F 组在体验自然结束后，等待下一次有效吸气起点，再触发原有 3 秒展开动画。A/B/C 组继续采集，但不由呼吸触发。动画速度与展开逻辑沿用原项目。
6. 完成最终问卷后停止 Play，再在采集窗口按 Ctrl+C。**电脑采集从启动采集程序持续到 Ctrl+C；Unity 记录从控制器初始化持续到退出 Play/应用或控制器销毁**，不会在问卷出现或提交时提前停止。

电脑运行 Unity Editor / Windows 程序时无需改地址。若以后改用独立 Quest APK，USB 呼吸带仍接电脑，需重新构建 APK，并在 PowerShell 启动：

```powershell
& 'E:\anaconda3\python.exe' -B 'D:\unityprogramme\SereneNight_Test\Tools\PhysiologySync\vernier_usb.py' --target <头显实际局域网IPv4>
```

尖括号是占位符。电脑与头显需处于可互通的可信局域网；使用 UDP 5006。当前未连接头显或构建 APK。

## 怎样得到“呼吸随时间变化”

**电脑原始波形**：`D:\Codexput\SereneNightResponses\Vernier\<标识>_vernier_raw.csv`。

- `force_N` 是真实 Force 通道，单位 N；反映胸廓呼吸努力，不能解释为肺容量、气流量或血氧。
- `pc_receive_seconds` 是电脑收到该批数据的单调时钟时间；减去首行时间，即得到相对接收时间。
- `utc_receive` 是 UTC 接收日期时间，用于关联外部记录，不应用其差值替代单调时钟。
- `sample_index` 保留每个样本；`nominal_sample_seconds` 为样本索引 × 请求的 0.05 秒间隔，**只是名义采样时间，不是设备实测时钟**。USB 批量返回的样本可能具有相同接收时间，`batch_index`、`batch_size` 可用于识别批次。
- 请求采样率为 20 Hz，SDK 拒绝该采样周期时会报错。未有硬件证明实际采样率与传输延迟。

**Unity 同步波形与事件**：电脑 Editor / Windows 默认保存到 `D:\Codexput\SereneNightResponses\EyeTracking`。

同一会话使用相同文件前缀：

| 文件 | 内容 |
| --- | --- |
| `<session_id>_respiration.csv` | 原始 Force 样本、接收上下文、吸气与问卷事件 |
| `<session_id>_clock_sync.csv` | 软件校时的原始测量 |
| `<session_id>_session.json` | 文件关联、时钟说明、接收/丢行计数与错误 |
| `<session_id>.csv` | 原有眼动记录，眼动不可用不会阻止呼吸记录 |

独立头显的文件在该应用的 `Application.persistentDataPath/EyeTracking`，可使用原项目的导出方法复制到 D 盘。

**查看曲线最直接的方法**：把任一 `*_vernier_raw.csv` 或 `*_respiration.csv` 拖到本文件夹中的 **`查看呼吸曲线.cmd`** 上。它会生成并打开本地 HTML，支持调整时间范围、鼠标查看时间/幅值；生成文件在 `D:\Codexput\SereneNightResponses\Plots`。原始 CSV 不会被覆盖，也不会上传。

横轴使用首个样本起的接收时间，纵轴为 Force（N）；接收间隔超过 0.5 秒时曲线断开。对于 Unity 文件，橙色竖线表示检测到的吸气起点，事件表也列出问卷动画时刻；相邻检测起点的间隔可换算检测估计的瞬时呼吸频率 `60 / 间隔秒数`，首个事件无频率值。漏检、体动和误检会影响这个估计。

如使用 Excel：打开电脑原始 CSV，用 `pc_receive_seconds` 减去首行的该值作为 X 轴，以 `force_N` 作 Y 轴，插入散点折线图。不要把样本行号直接当作实测秒数。

## 关键字段与边界

- `kind=sample` 是原始样本；`kind=state` 是状态；`kind=event` 是检测或实验事件。无信号时不会用零值补齐。
- `app_seconds` 是校时后映射到 Unity 的电脑接收时间；仅 `sync_valid=1` 时有值。`receive_app_seconds` 是 Unity 收到包的时刻。`time_basis=pc_receive` 明确表示尚无硬件采样时刻映射。
- `inhale_confirmed` 事件的 `event_onset_app_seconds` 是平滑波形低点的估计时刻，`event_confirmed_app_seconds` 是上升幅度达阈值后的确认时刻。触发发生在确认后一个可处理的 Unity 帧，存在滤波、确认、网络和帧延迟，不能承诺生理吸气起点瞬时触发。
- `questionnaire_animation_started` 记录问卷开始时刻；`phase_*` 为实验阶段变化。记录中 group 编号 A=0 至 F=5，phase 沿用工程枚举。
- D/E/F 只接受体验结束后、最近 1.5 秒以内的检测起点；接收延迟超过 0.5 秒的信号、未校时样本、非 N 单位、乱序重复包和暂停期间信号只记录，不触发。体验结束前的起点不会因迟到而触发，触发后不反复启动动画。
- 校准期用 10 秒的受力范围估计幅度，范围低于 0.15 N 时继续等待；因果平滑时间常数 0.12 秒，上升/下降滞回阈值取 `max(0.08 N, 校准范围×10%)`，相邻起点至少间隔 1 秒。断连/暂停后重新校准。该经验算法需要真实胸带核对，体动、咳嗽、松紧变化可能导致误检。
- 没有新数据超过 1.5 秒时 Unity 标记断连。电脑 5 秒无 Force 数据会报错退出，已有 CSV 保留；检查连接后重新启动会生成新文件，不掩盖中断。异常关闭可能损失最后约 1 秒尚未刷新的缓冲数据。
- `sequence_state`、`sequence_gap_observed`、`queue_dropped_rows` 和会话 JSON 用于检查传输与保存完整性。UDP 发送成功不等于已接收；电脑原始 CSV 是独立备份。软件校时与 RTT 不等于硬件同步精度。

原有眼动配对脚本 `Tools/PhysiologySync/align_recordings.py` 可继续使用同前缀文件。眼动不可用时仍有独立呼吸 CSV；不要把无效眼动帧当作有效测量。

## 环境与验证

复用 Vernier 官方 [godirect-py](https://github.com/VernierST/godirect-py)（本机安装 1.2.1）与项目现有 UDP 时钟协议。依赖位于 `D:\Codexput\VernierBreathingRuntime\packages`，使用已有 `E:\anaconda3\python.exe`（Python 3.13），未安装到 C 盘。首次硬件识别可参阅 [官方 GDX-RB 手册](https://www.vernier.com/manuals/gdx-rb/)；[官方 Python 通道说明](https://www.vernier.com/til/19229) 确认 Force 为通道 1。

已完成：Unity 项目运行时代码编译；实际控制器源码配合测试替身的 A–F 状态逻辑检查；吸气检测器平直、噪声、正常周期、无效值与断连检查；实际 Python 中转与 C# 接收器的本机 UDP 联调，覆盖校时、暂停、序号空缺、重复包、CSV 落盘与 HTML 导出。人工测试数据仅在本次 `work` 目录，不是实验数据。

当前 USB 枚举为 **0 台 Go Direct 设备**，未完成真实胸带、佩戴状态、物理同步精度或 Unity 真机画面的联测。开始正式实验前，需要接上 GDX-RB，确认曲线随自然吸气上升，并用一次短试验核对 D/E/F 的触发时机。

修改前文件保存在本交付目录 `Before`，部署源文件位于 `Patch`。
