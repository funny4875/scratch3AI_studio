using System;
using System.IO;
using System.IO.Compression;
using System.Diagnostics;
using System.Net;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Drawing;
using System.Text;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Collections.Generic;
using System.Web.Script.Serialization;

class Launcher : Form {
 const string Version = "0.3.1";
 readonly string data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ScratchWorkshopServerData");
 readonly string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ScratchWorkshopServerRuntime", Version);
 readonly Label status = new Label();
 Process server;
 string websiteUrl = null;
 readonly object logLock = new object();
 Launcher() {
  Text = "Scratch AI 創作坊伺服器 v" + Version;
  Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
  ClientSize = new Size(520, 250); StartPosition = FormStartPosition.CenterScreen;
  var start = new Button { Text="啟動伺服器", Left=25, Top=25, Width=145, Height=42 };
  var stop = new Button { Text="停止伺服器", Left=185, Top=25, Width=145, Height=42 };
  var open = new Button { Text="開啟網站", Left=345, Top=25, Width=145, Height=42 };
  status.SetBounds(25,85,470,100); status.Text="尚未啟動。首次啟動需解壓縮程式。";
  var help = new Label { Text="資料及設定："+data, Left=25, Top=195, Width=470, Height=40 };
  Controls.AddRange(new Control[] {start,stop,open,status,help});
  start.Click += async (s,e) => { start.Enabled=false; try { await StartServer(); } catch(Exception x) { status.Text="啟動失敗："+x.Message; } finally { start.Enabled=true; } };
  stop.Click += (s,e) => StopServer();
  open.Click += (s,e) => { try { if (websiteUrl == null) { MessageBox.Show("請先啟動伺服器。"); return; } Process.Start(websiteUrl); } catch(Exception x) { MessageBox.Show(x.Message); } };
  FormClosing += (s,e) => { if(server!=null && !server.HasExited) { if(MessageBox.Show("關閉視窗會停止本伺服器。確定停止？","Scratch AI 創作坊",MessageBoxButtons.YesNo)!=DialogResult.Yes) e.Cancel=true; else StopServer(); } };
  Shown += async (s,e) => { start.Enabled=false; try { await StartServer(); } catch(Exception x) { status.Text="啟動失敗："+x.Message; } finally { start.Enabled=true; } await CheckUpdates(); };
 }
 async Task StartServer() {
  if(server!=null && !server.HasExited) { status.Text="伺服器已在運行。"; return; }
  string chosen = ChooseAddress();
  if (chosen == null) { status.Text="已取消啟動。"; return; }
  status.Text="正在準備伺服器，請稍候…";
  await Task.Run(() => { string marker=Path.Combine(root,".ready"); if(!File.Exists(marker)) { string temp=root+".install-"+Guid.NewGuid().ToString("N"); Directory.CreateDirectory(temp); try {
   using (var zip=ZipFile.OpenRead(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"payload.zip"))) {
    int done=0,total=zip.Entries.Count; string basePath=Path.GetFullPath(temp)+Path.DirectorySeparatorChar;
    foreach(var entry in zip.Entries) {
     string dest=Path.GetFullPath(Path.Combine(temp,entry.FullName));
     if (!dest.StartsWith(basePath,StringComparison.OrdinalIgnoreCase)) throw new IOException("安裝包路徑無效。");
     if (String.IsNullOrEmpty(entry.Name)) Directory.CreateDirectory(dest);
     else { Directory.CreateDirectory(Path.GetDirectoryName(dest)); entry.ExtractToFile(dest); }
     done++; if(done % 100 == 0 || done==total) { int percent=done*100/Math.Max(1,total); Progress("首次準備程式中："+percent+"%\r\n請稍候，首次啟動可能需要數分鐘。"); }
    }
   }
   File.WriteAllText(Path.Combine(temp,".ready"),Version); if(Directory.Exists(root)) throw new IOException("執行檔目錄已存在但未完成，請檢查："+root); Directory.Move(temp,root);
  } finally { if(Directory.Exists(temp)) Directory.Delete(temp,true); } } });
  string configPath=Path.Combine(data,"server.json");
  bool proxy=false; int port=8080;
  if (File.Exists(configPath)) {
   var settings = new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(File.ReadAllText(configPath));
   if(settings.ContainsKey("behind_https_proxy")) proxy=Convert.ToBoolean(settings["behind_https_proxy"]);
   if(settings.ContainsKey("port")) port=Convert.ToInt32(settings["port"]);
  }
  if (proxy) {
   websiteUrl="http://127.0.0.1:"+port+"/studios";
   MessageBox.Show("目前已設定 HTTPS 反向代理：後端維持在 127.0.0.1。請在 Caddy 或 IIS 設定選擇的 IP（"+chosen+"）及相符憑證；此程式不會自動修改代理或憑證。", "HTTPS 設定");
  } else websiteUrl="http://"+chosen+":"+port+"/studios";
  var p = new ProcessStartInfo(Path.Combine(root,"runtime","python.exe"),"server.py") {WorkingDirectory=root, UseShellExecute=false, CreateNoWindow=true, RedirectStandardError=true, RedirectStandardOutput=true, StandardErrorEncoding=Encoding.UTF8, StandardOutputEncoding=Encoding.UTF8};
  p.EnvironmentVariables["PYTHONUTF8"]="1"; p.EnvironmentVariables["SCRATCH_DATA_DIR"]=data; p.EnvironmentVariables["SCRATCH_HOST"]=proxy ? "127.0.0.1" : chosen;
  server=Process.Start(p); server.OutputDataReceived+=(s,e)=>{if(e.Data!=null) Append(e.Data);}; server.ErrorDataReceived+=(s,e)=>{if(e.Data!=null) Append(e.Data);};
  server.BeginOutputReadLine(); server.BeginErrorReadLine();
  status.Text="伺服器啟動中，正在確認網站回應…";
  bool ready=false;
  for(int i=0;i<45;i++) {
   await Task.Delay(1000);
   if(server.HasExited) break;
   try { using(var client=new WebClient()) { client.Proxy=null; var result=await client.DownloadStringTaskAsync(new Uri((proxy ? "http://127.0.0.1:"+port : "http://"+chosen+":"+port)+"/_health")); if(result.Contains("scratch-ai-studio")){ready=true;break;} } } catch(WebException) {}
  }
  if(!ready) { if(server!=null && !server.HasExited){server.Kill();server.WaitForExit(5000);} throw new Exception("伺服器未能正常啟動，請檢查埠是否被佔用，或查看資料目錄中的 server.log。"); }
  status.Text = "伺服器程序已啟動。\r\n"+(proxy ? "本機後端：" : "網站網址：")+websiteUrl+"\r\n"+(proxy ? "HTTPS 網址請依代理設定。" : "其他電腦連線需設定防火牆；攝影機使用需 HTTPS。 ");
 }
 static string ChooseAddress() {
  var addresses = new List<KeyValuePair<string,string>>();
  addresses.Add(new KeyValuePair<string,string>("127.0.0.1", "127.0.0.1 — 僅此電腦"));
  foreach (var nic in NetworkInterface.GetAllNetworkInterfaces()) {
   if (nic.OperationalStatus != OperationalStatus.Up || nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
   foreach (var ip in nic.GetIPProperties().UnicastAddresses) {
    if (ip.Address.AddressFamily != AddressFamily.InterNetwork) continue;
    string value=ip.Address.ToString();
    if (value.StartsWith("169.254.") || value.StartsWith("127.")) continue;
    addresses.Add(new KeyValuePair<string,string>(value, value+" — "+nic.Name));
   }
  }
  using(var dialog=new Form { Text="選擇網站服務的 IP 位址", StartPosition=FormStartPosition.CenterParent, ClientSize=new Size(520,180), FormBorderStyle=FormBorderStyle.FixedDialog, MaximizeBox=false, MinimizeBox=false }) {
   var label=new Label {Text="請選擇要提供網站服務的網路介面：", Left=20, Top=18, Width=480};
   var combo=new ComboBox {Left=20,Top=50,Width=480,DropDownStyle=ComboBoxStyle.DropDownList};
   foreach (var a in addresses) combo.Items.Add(a.Value);
   combo.SelectedIndex=addresses.Count > 1 ? 1 : 0;
   var ok=new Button {Text="啟動",DialogResult=DialogResult.OK,Left=300,Top=110,Width=95};
   var cancel=new Button {Text="取消",DialogResult=DialogResult.Cancel,Left=405,Top=110,Width=95};
   dialog.Controls.AddRange(new Control[] {label,combo,ok,cancel}); dialog.AcceptButton=ok; dialog.CancelButton=cancel;
   return dialog.ShowDialog()==DialogResult.OK ? addresses[combo.SelectedIndex].Key : null;
  }
 }
 void Progress(string text) { if(IsDisposed)return; try { BeginInvoke((Action)(()=>{status.Text=text;})); } catch {} }
 void Append(string text) { try { lock(logLock) { Directory.CreateDirectory(data); File.AppendAllText(Path.Combine(data,"server.log"),DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss ")+" "+text+Environment.NewLine); } } catch {} }
 void StopServer() { if(server!=null && !server.HasExited) { server.Kill(); server.WaitForExit(5000); server.Dispose(); server=null; status.Text="伺服器已停止。"; } else status.Text="伺服器未在運行。"; }
 async Task CheckUpdates() { try {
  var info=await Task.Run(()=>{using(var c=new WebClient()){c.Headers.Add("User-Agent","ScratchWorkshopServer");c.Headers.Add("Accept","application/vnd.github+json");return c.DownloadString("https://api.github.com/repos/funny4875/scratch3AI_studio/releases/latest");}});
  var m=System.Text.RegularExpressions.Regex.Match(info,"\"tag_name\"\\s*:\\s*\"([^\"]+)\"");
  if(m.Success && m.Groups[1].Value.TrimStart('v')!=Version && MessageBox.Show("發現版本 "+m.Groups[1].Value+"。要開啟 GitHub 發布頁查看更新嗎？","版本更新",MessageBoxButtons.YesNo)==DialogResult.Yes) Process.Start("https://github.com/funny4875/scratch3AI_studio/releases/latest");
 } catch {} }
 static int SelfTest(string target) {
  string path=Path.GetFullPath(target);
  if(Directory.Exists(path) && Directory.GetFileSystemEntries(path).Length!=0) throw new IOException("測試目錄必須是空的");
  Directory.CreateDirectory(path);string runtime=Path.Combine(path,"runtime-files"), testData=Path.Combine(path,"data");
  ZipFile.ExtractToDirectory(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"payload.zip"),runtime);
  var socket=new System.Net.Sockets.TcpListener(IPAddress.Loopback,0);socket.Start();int port=((IPEndPoint)socket.LocalEndpoint).Port;socket.Stop();
  var p=new ProcessStartInfo(Path.Combine(runtime,"runtime","python.exe"),"server.py") {WorkingDirectory=runtime,UseShellExecute=false,CreateNoWindow=true};
  p.EnvironmentVariables["SCRATCH_DATA_DIR"]=testData;p.EnvironmentVariables["SCRATCH_HOST"]="127.0.0.1";p.EnvironmentVariables["SCRATCH_PORT"]=port.ToString();p.EnvironmentVariables["PYTHONUTF8"]="1";
  using(var proc=Process.Start(p)) { try { for(int i=0;i<60;i++){if(proc.HasExited)throw new Exception("測試伺服器提前結束");try {using(var wc=new WebClient()){string health=wc.DownloadString("http://127.0.0.1:"+port+"/_health");if(health.Contains("scratch-ai-studio") && wc.DownloadString("http://127.0.0.1:"+port+"/editor/").Contains("EasyScratch"))return 0;}}catch(WebException){}System.Threading.Thread.Sleep(1000);}throw new Exception("測試逾時");} finally {if(!proc.HasExited){proc.Kill();proc.WaitForExit();}} }
 }
 [STAThread] static int Main(string[] args) {if(args.Length==2 && args[0]=="--self-test"){try{return SelfTest(args[1]);}catch{return 1;}}Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);Application.Run(new Launcher());return 0;}
}
