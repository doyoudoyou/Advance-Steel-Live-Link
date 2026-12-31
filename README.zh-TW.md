# Advance Steel Live Link

[English](README.md) | 繁體中文

**Grasshopper** 與 **Autodesk Advance Steel 2027** 的即時連結外掛。用 Grasshopper 建梁、板、螺栓、焊接、切口和原生接頭，拖動滑桿，Advance Steel 的模型就跟著變。

操作方式參考 Grasshopper–Tekla Live Link；元件有對應的 Dynamo 節點時，名稱沿用 [Dynamo for Advance Steel](https://github.com/DynamoDS/Dynamo-Advance-Steel)。

![元件圖示](docs/icons-sheet.png)

*部分元件圖示，完整清單見 [COMPONENTS](docs/COMPONENTS.md)(英文)。*

## 功能

- **建立原生物件**：直梁、彎梁、多段梁、展開梁、板、折板、扭轉折板、螺栓、錨栓、剪力釘、焊接、AS 接頭。
- **加工特徵**：切口、平面切、斜接、多邊形切口、切角，以及圓孔、長孔、盲孔、螺紋孔、埋頭孔。
- **處理既有模型**：在 AS 點選物件，讀取幾何和屬性，也可以修改。多數情況下，刪除元件就會還原原值。
- **輸出成 AutoCAD 圖元**：點、曲線、Brep、Rhino 圖塊。
- **連結會保留**：標記存在 DWG 裡，存檔重開後仍接得上。**Bake** 會解除連結並保留物件。
- **寫入前先檢查**：整批先驗證，寫入後再讀回比對，任何一項失敗就整批退回。
- **出圖**：相機、出圖前檢查、執行出圖流程。

## 需求

| | |
|---|---|
| Advance Steel | **只支援 2027** |
| Rhino + Grasshopper | Rhino 8(以 .NET Core 執行)或 Rhino 9 |
| Windows | 64 位元 |

不支援鋼筋。

## 快速開始

1. 從 [Releases](https://github.com/doyoudoyou/Advance-Steel-Live-Link/releases) 下載 zip 並解壓縮。
2. 把 `grasshopper\` 裡的三個檔案複製到 `%APPDATA%\Grasshopper\Libraries\ASLL.LiveLink\`。
3. 執行 `launcher\install-launcher.cmd`，在 AS 加上連線按鈕，不需要管理員權限。
4. 在 AS 開啟圖檔，按 **HH Tools > Live Link > Live Link Connect**。第一次要選 `advance-steel\AsLiveLink.Server.dll`。
5. 等約 30 秒後開啟 Grasshopper，元件在 **AS Live Link** 分頁。

完整步驟、第一個範例和疑難排解見[安裝說明](docs/zh-TW/INSTALL.md)。

> [!IMPORTANT]
> 請先用模型的複本試用。畫布開著時，刪除或停用元件會刪掉它在 AS 建立的物件。

## 文件

- [安裝與第一次使用](docs/zh-TW/INSTALL.md)
- [使用說明](docs/zh-TW/USER-GUIDE.md)
- [元件清單](docs/COMPONENTS.md)(英文)
- [架構](docs/ARCHITECTURE.md)(英文)
- [執行測試](tests/README.md)(英文)

## 狀態

目前版本 **1.8.8**。開發和測試都在同一台電腦上進行，使用 GBR 範本、Rhino 8.24 與 Rhino 9.2。以下尚未驗證：

- 在從未裝過 Live Link 的電腦上第一次安裝
- 很大的模型與長時間執行
- 其他版本的 Advance Steel，以及多數地區設定

問題請回報到 [Issues](https://github.com/doyoudoyou/Advance-Steel-Live-Link/issues)，並附上 AS 與 Rhino 版本、元件訊息和 `%TEMP%\asll_gh.log`。張貼前請先確認紀錄檔裡沒有案名。

## 授權

[MIT](LICENSE)。Copyright (c) 2026 doyoudoyou.

本專案為獨立開發，與 Autodesk、Robert McNeel & Associates、Trimble 無關，也未經其認可。各產品名稱為其所有者的商標。本專案不含這些產品的組件、圖片或資料檔。
