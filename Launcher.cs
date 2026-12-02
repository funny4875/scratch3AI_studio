using System;
using System.IO;
using System.IO.Compression;
using System.Diagnostics;
using System.Net;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Drawing;

class Launcher : Form {
 const string Version = "0.1.0";
 readonly string data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ScratchWorkshopServerData");
 readonly string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ScratchWorkshopServerRuntime", Version);
 readonly Label status = new Label();
 Process server;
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
  open.Click += (s,e) => { try { Process.Start("http://127.0.0.1:8080/studios"); } catch(Exception x) { MessageBox.Show(x.Message); } };
  FormClosing += (s,e) => { if(server!=null && !server.HasExited) { if(MessageBox.Show("關閉視窗會停止本伺服器。確定停止？","Scratch AI 創作坊",MessageBoxButtons.YesNo)!=DialogResult.Yes) e.Cancel=true; else StopServer(); } };
  Shown += async (s,e) => { start.Enabled=false; try { await StartServer(); } catch(Exception x) { status.Text="啟動失敗："+x.Message; } finally { start.Enabled=true; } await CheckUpdates(); };
 }
 async Task StartServer() {
  if(server!=null && !server.HasExited) { status.Text="伺服器已在運行。"; return; }
  status.Text="正在準備伺服器，請稍候…";
  await Task.Run(() => { string marker=Path.Combine(root,".ready"); if(!File.Exists(marker)) { string temp=root+".install-"+Guid.NewGuid().ToString("N"); Directory.CreateDirectory(temp); try { ZipFile.ExtractToDirectory(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"payload.zip"),temp); File.WriteAllText(Path.Combine(temp,".ready"),Version); if(Directory.Exists(root)) throw new IOException("執行檔目錄已存在但未完成，請檢查："+root); Directory.Move(temp,root); } finally { if(Directory.Exists(temp)) Directory.Delete(temp,true); } } });
  var p = new ProcessStartInfo(Path.Combine(root,"runtime","python.exe"),"server.py") {WorkingDirectory=root, UseShellExecute=false, CreateNoWindow=true, RedirectStandardError=true, RedirectStandardOutput=true};
  p.EnvironmentVariables["PYTHONUTF8"]="1"; p.EnvironmentVariables["SCRATCH_DATA_DIR"]=data;
  server=Process.Start(p); server.OutputDataReceived+=(s,e)=>{if(e.Data!=null) Append(e.Data);}; server.ErrorDataReceived+=(s,e)=>{if(e.Data!=null) Append(e.Data);};
  server.BeginOutputReadLine(); server.BeginErrorReadLine(); await Task.Delay(1500);
  if(server.HasExited) throw new Exception("程序已結束，請檢查顯示的錯誤或埠是否被佔用。");
  Append("伺服器程序已啟動；請按「開啟網站」確認。");
 }
 void Append(string text) { if(IsDisposed)return; try { BeginInvoke((Action)(()=>{status.Text=text.Length>300?text.Substring(0,300):text;})); } catch {} }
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
