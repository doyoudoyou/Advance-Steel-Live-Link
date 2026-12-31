# 安裝與第一次使用

[English](../INSTALL.md) | 繁體中文

## 需要的東西

| 項目 | 版本 |
|---|---|
| Autodesk Advance Steel | **2027**(只支援這一版) |
| Rhino + Grasshopper | Rhino 8(.NET Core，測於 8.24)或 Rhino 9(測於 9.2) |
| .NET SDK | 10 與 8，只有自己編譯時需要 |

**Rhino 8 必須以 .NET Core 執行。**在 Rhino 執行 `SetDotNetRuntime`，選 `NETCore`，再重開 Rhino。`SystemInfo` 可以查看目前的執行環境。如果是 .NET Framework，Grasshopper 會報 `System.Runtime, Version=8.0.0.0` 無法載入。

實測切到 .NET Core 後，Tekla 2024 的 Grasshopper 外掛載入失敗。

## 1. 安裝 Grasshopper 外掛

1. 關閉 Rhino。
2. 建立資料夾 `%APPDATA%\Grasshopper\Libraries\ASLL.LiveLink\`。
3. 把 zip 裡 `grasshopper\` 的三個檔案放進去：`ASLL.LiveLink.gha`、`AsLiveLink.Contracts.dll`、`ASLL.LiveLink.deps.json`。
4. 如果檔案的「內容」視窗有「解除封鎖」，請勾選。
5. 開啟 Rhino 與 Grasshopper，會出現 **AS Live Link** 分頁。

`Libraries` 下只能放一份，放兩份會報重複的元件 ID。

## 2. 在 Advance Steel 載入 Server

Server 是在 AS 裡執行的部分。`AsLiveLink.Server.dll` 和 `AsLiveLink.Contracts.dll` 要放在同一個資料夾。

### 用按鈕(建議)

1. 關閉 AS，執行 `launcher\install-launcher.cmd`，只會安裝給目前的使用者。
2. 開啟 AS 和圖檔。
3. 按 **HH Tools > Live Link > Live Link Connect**。
4. 第一次要選 `advance-steel\AsLiveLink.Server.dll`，之後會記住。要換路徑請執行 `ASLL_CONNECT_PATH`。
5. 如果出現「Security - Unsigned Executable File」，選「載入一次」或「一律載入」。DLL 沒有程式碼簽章。

`uninstall-launcher.cmd` 可以移除按鈕。

### 手動

1. 執行 `NETLOAD`，選 `AsLiveLink.Server.dll`。
2. 執行 `ASLL_PIPE_START`。

每次開 AS 都要重新載入 Server。**開圖後請等約 30 秒**再使用元件，在那之前 AS 會拒絕寫入。

## 3. 第一個範例

`make_canvas_quickstart.py`(zip 的 `example\`，或 repo 的 `tests/gh/canvas/`)會產生一個小範例：一根梁、一塊板，和一組穿過兩者的螺栓。

1. 在 Rhino 執行 `-_RunPythonScript`，選這個檔案，它會在「文件」產生 `ASLL_quickstart.gh`。
2. 用 Grasshopper 開啟這個檔案。
3. AS 會出現一根梁、一塊板和 2×2 的螺栓組，梁和板各有 4 個孔。
4. 拖動滑桿 **L**，梁會變長或變短，板和螺栓不動。

範例使用斷面 `UB254X146X31`，你的 AS 斷面資料庫裡要有這個斷面。

## 更新

1. 關閉 Rhino 與 AS。
2. 換掉三個 Grasshopper 檔案和 `advance-steel\` 的 DLL，並重新執行 `install-launcher.cmd`。
3. 外掛和 Server 一定要用同一個版本，否則元件會顯示 **Version mismatch** 警告。

舊畫布可以照常開啟。行為有改變時會寫在 [Release 說明](https://github.com/doyoudoyou/Advance-Steel-Live-Link/releases)。

## 常見狀況

| 現象 | 處理 |
|---|---|
| Grasshopper 報 `Could not load ... System.Runtime, Version=8.0.0.0` | Rhino 8 在 .NET Framework 模式。執行 `SetDotNetRuntime`，選 `NETCore`，重開 |
| `Advance Steel server not found (no discovery file)` | Server 沒有啟動。按連線按鈕或執行 `ASLL_PIPE_START`，再雙擊元件 |
| `Cannot connect to AsLiveLink-...` | `%TEMP%\asll_pipe.json` 是上一次留下的，重新載入 Server |
| `... timed out after ... ms` | AS 正在忙或開著對話框。關掉後雙擊元件 |
| `... its document is not registered yet` | 圖檔剛開啟。等 30 秒再雙擊元件 |
| `Version mismatch: ...` | 外掛和 Server 不是同一版。用同一個 zip 重裝，並重開 AS |
| 元件紅色，訊息 `#0: failed ...` | 輸入被拒絕，什麼都沒寫入。`#0` 是清單的第一項 |
| 同時開兩個 AS | Grasshopper 連到最後執行 `ASLL_PIPE_START` 的那一個 |

紀錄檔：`%TEMP%\asll_gh.log`(Grasshopper)、`%TEMP%\asll_spike.log`(Server)、`%APPDATA%\AsLiveLink\launcher.log`(按鈕)。

## 自行編譯

見英文版的 [Build from source](../INSTALL.md#build-from-source)。
