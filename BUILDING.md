# 建置資訊

目前發行安裝檔由 Windows x64、WiX 5、.NET Framework C# 編譯器與 Python 3.13 建置。請只在乾淨環境建置，切勿將帳號資料庫、上傳檔、私鑰或 `.env` 複製進安裝包。

1. 從 `scratch3` 安裝依賴並執行 `scripts/install-custom-extensions.js`。如使用 `npm install --ignore-scripts`，需另外執行 scratch-l10n 的 `scripts/build-data.js` 產生語系資料，再以 `NODE_OPTIONS=--openssl-legacy-provider` 執行 webpack。編輯器資產位於 `scratch3/build`。執行和發布應使用固定依賴版本，並檢查上游相容性。
2. 安裝包結構見 `server.py`：`app` 放 Flask 程式與模板；`editor` 放 webpack 輸出，且 `index.html` 的 `static` 網址需指向 `/editor/static`、作品頁使用同源 `/program/`；`runtime` 放 Python 3.13 x64 embeddable package 及相容的套件；Python 的 `python313._pth` 須包含 `Lib/site-packages`。安裝包應包含 `waitress==3.0.2`。這裡的 `app` 是部署版，資料儲存位置由 `SCRATCH_DATA_DIR` 決定。
3. 將上述三個目錄、`server.py`、Caddy Windows x64 執行檔及其 Apache-2.0 授權放入 `payload.zip`（分別為 `caddy/caddy.exe` 和 `caddy/LICENSE.txt`），排除個人資料、測試 CA 與所有私鑰，再使用 C# 編譯器建置 `Launcher.cs`、`icon.ico`。執行 `wix build -arch x64 installer.wxs -out ScratchAIStudio.msi`。本版使用 Caddy 2.11.9；應從官方來源取得並驗證版本及雜湊。
4. 在隔離目錄執行 `ScratchWorkshopServer.exe --self-test <空目錄>`；再測試 MSI 安裝、啟動、健康狀態、登入、儲存與還原。打包腳本與乾淨機器從原始碼重建流程仍需改善，目前不應宣稱可重現建置。

先前測試安裝檔包含 Python 3.13.11 embeddable package；下載時比對了 python.org Sigstore 文件中的 SHA-256 摘要。這種比對不是完整的 Sigstore 簽章與身分驗證。Python 及套件升級需重新測試與掃描。
