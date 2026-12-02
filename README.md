# Scratch AI 創作坊伺服器 v0.1.0

Windows 11／Windows Server 2025 x64 測試版。安裝 MSI 後，從桌面或開始選單啟動伺服器控制視窗。首次啟動會解壓執行環境；關閉控制視窗會停止伺服器。

預設只監聽 `127.0.0.1:8080`，本機可開啟 http://127.0.0.1:8080/studios。需要 .NET Framework 4.7.2 以上和 x64 Windows；程式包內包含 Python，不需要另外安裝 Node.js 或 Python。首次執行和後續啟動不需下載 Python 或 npm 套件。瀏覽器使用模型時仍可能需要網路。

## 資料與備份

資料、設定和自動產生的金鑰在 `%LOCALAPPDATA%\ScratchWorkshopServerData`。伺服器資料和程式分開；停止伺服器後備份整個資料目錄並驗證還原。安裝或移除 MSI 不會清除資料目錄。不同 Windows 登入帳號使用不同資料，請固定使用同一個服務帳號；此版是互動式控制程式，並非 Windows 背景服務，需登入後啟動且保持視窗開啟。

舊開發版作品不會自動匯入。不可將開發電腦的密鑰或帳號資料放進公開程式庫。原有作品請先另行備份，遷移需要另做驗證。

## 設定校內 HTTPS

正式提供師生使用前，須完成權限及安全檢查。先建立校內 DNS 指向伺服器，部署受學生瀏覽器信任且與網域相符的憑證，再設定 Caddy 或 IIS 做 HTTPS 反向代理到 `127.0.0.1:8080`，並僅允許指定網段連至代理的 HTTPS 入口。範例見 `Caddyfile.example`，憑證與私鑰不要放入程式庫。

停止控制程式後編輯資料目錄 `server.json`：將 `host` 保持 `127.0.0.1`、`port` 保持 8080，將 `behind_https_proxy` 設為 `true`，再啟動。此模式信任本機反向代理的 forwarded headers，不能把後端綁定外部介面。僅有憑證檔案不代表已完成代理、信任鏈、DNS 與防火牆設定。

本機版本沿用免電子郵件驗證的註冊及其他開發功能，尚未完成全面資安審查、實際多人壓力測試及 Windows Server 2025 現場測試；請勿在這些工作完成前對校網或網際網路開放。HTTP 區網網址不能可靠使用攝影機，應使用受信任 HTTPS。不同瀏覽器、使用者與防火牆環境仍需實測。

## 來源與授權

編輯器基於 clearlove8888/scratch3（BSD-3-Clause）；ML2Scratch、Posenet2Scratch、Facemesh2Scratch 來自 champierre 各上游，請保留其授權文件。社群部分基於 luleoa12/CAC-MakeCore，原始倉庫未發現明確授權檔，散布或正式使用前應確認權利。此版本僅供測試。

啟動時會嘗試查詢 `funny4875/scratch3AI_studio` 的最新公開 GitHub Release；有新版時詢問是否開啟發布頁，不自動下載或安裝。私人儲存庫或離線狀態可能無法查詢，伺服器仍可使用。
