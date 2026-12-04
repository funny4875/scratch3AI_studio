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
using System.Security.Cryptography;

class Launcher : Form {
 const string Version = "0.5.1";
 readonly string data = Environment.GetEnvironmentVariable("SCRATCH_STUDIO_DATA_DIR") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ScratchWorkshopServerData");
 readonly string root = Environment.GetEnvironmentVariable("SCRATCH_STUDIO_RUNTIME_DIR") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ScratchWorkshopServerRuntime", Version);
 readonly Label status = new Label();
 Process server;
 Process gateway;
 string certificatePath;
 string websiteUrl = null;
 readonly object logLock = new object();
 Launcher() {
  Text = "Scratch AI 創作坊伺服器 v" + Version;
  Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
  ClientSize = new Size(520, 300); StartPosition = FormStartPosition.CenterScreen;
  var start = new Button { Text="啟動伺服器", Left=25, Top=25, Width=145, Height=42 };
  var stop = new Button { Text="停止伺服器", Left=185, Top=25, Width=145, Height=42 };
  var open = new Button { Text="開啟網站", Left=345, Top=25, Width=145, Height=42 };
  status.SetBounds(25,85,470,140); status.Text="尚未啟動。首次啟動需解壓縮程式。";
  var cert = new Button { Text="查看測試根憑證", Left=25, Top=235, Width=155, Height=32 };
  cert.Click += (s,e) => { if(certificatePath!=null && File.Exists(certificatePath)) Process.Start("explorer.exe", "/select,\""+certificatePath+"\""); else MessageBox.Show("選擇網路 IP 並啟動後，才會產生測試根憑證。"); };
  var help = new Label { Text="資料及設定："+data, Left=195, Top=235, Width=300, Height=45 };
  Controls.AddRange(new Control[] {start,stop,open,status,cert,help});
  start.Click += async (s,e) => { start.Enabled=false; try { await StartServer(); } catch(Exception x) { status.Text="啟動失敗："+x.Message; } finally { start.Enabled=true; } };
  stop.Click += (s,e) => StopServer();
  open.Click += (s,e) => { try { if (websiteUrl == null) { MessageBox.Show("請先啟動伺服器。"); return; } Process.Start(websiteUrl); } catch(Exception x) { MessageBox.Show(x.Message); } };
  FormClosing += (s,e) => { if(server!=null && !server.HasExited) { if(MessageBox.Show("關閉視窗會停止本伺服器。確定停止？","Scratch AI 創作坊",MessageBoxButtons.YesNo)!=DialogResult.Yes) e.Cancel=true; else StopServer(); } };
  Shown += async (s,e) => { var check=CheckUpdates(); start.Enabled=false; try { await StartServer(); } catch(Exception x) { status.Text="啟動失敗："+x.Message; } finally { start.Enabled=true; } await check; };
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
  bool managedHttps = !proxy && chosen != "127.0.0.1";
  if (proxy) {
   websiteUrl="http://127.0.0.1:"+port+"/studios";
   MessageBox.Show("目前已設定 HTTPS 反向代理：後端維持在 127.0.0.1。請在 Caddy 或 IIS 設定選擇的 IP（"+chosen+"）及相符憑證；此程式不會自動修改代理或憑證。", "HTTPS 設定");
  } else websiteUrl="http://localhost:"+port+"/studios";
  // Do not mistake an existing service's health response for our own process.
  if(IsListening(IPAddress.Loopback,port)) throw new IOException("本機後端埠 "+port+" 已被使用，請先停止佔用的服務。");
  var p = new ProcessStartInfo(Path.Combine(root,"runtime","python.exe"),"server.py") {WorkingDirectory=root, UseShellExecute=false, CreateNoWindow=true, RedirectStandardError=true, RedirectStandardOutput=true, StandardErrorEncoding=Encoding.UTF8, StandardOutputEncoding=Encoding.UTF8};
  p.EnvironmentVariables["PYTHONUTF8"]="1"; p.EnvironmentVariables["SCRATCH_DATA_DIR"]=data; p.EnvironmentVariables["SCRATCH_HOST"]=(proxy || managedHttps) ? "127.0.0.1" : chosen;
  if(managedHttps) p.EnvironmentVariables["SCRATCH_BEHIND_HTTPS_PROXY"]="1";
  server=Process.Start(p); server.OutputDataReceived+=(s,e)=>{if(e.Data!=null) Append(e.Data);}; server.ErrorDataReceived+=(s,e)=>{if(e.Data!=null) Append(e.Data);};
  server.BeginOutputReadLine(); server.BeginErrorReadLine();
  status.Text="伺服器啟動中，正在確認網站回應…";
  bool ready=false;
  for(int i=0;i<45;i++) {
   await Task.Delay(1000);
   if(server.HasExited) break;
   try { using(var client=new WebClient()) { client.Proxy=null; var result=await client.DownloadStringTaskAsync(new Uri(((proxy || managedHttps) ? "http://127.0.0.1:"+port : "http://"+chosen+":"+port)+"/_health")); if(result.Contains("scratch-ai-studio")){ready=true;break;} } } catch(WebException) {}
  }
  if(!ready) { if(server!=null && !server.HasExited){server.Kill();server.WaitForExit(5000);} throw new Exception("伺服器未能正常啟動，請檢查埠是否被佔用，或查看資料目錄中的 server.log。"); }
  if(managedHttps) {
   try { await StartGateway(chosen, port); }
   catch { StopServer(); throw; }
   status.Text="伺服器已啟動。\r\n本機："+websiteUrl+"\r\n校內：https://"+chosen+":5000/studios\r\n其他電腦須信任測試根憑證，並允許防火牆連線。";
  } else status.Text="伺服器已啟動。\r\n"+(proxy ? "本機後端：" : "網站網址：")+websiteUrl+"\r\n"+(proxy ? "HTTPS 網址請依代理設定。" : "本機使用 localhost，可啟用攝影機。");
 }
 async Task StartGateway(string address, int backendPort) {
  string executable=Path.Combine(root,"caddy","caddy.exe");
  if(!File.Exists(executable)) throw new IOException("找不到 HTTPS 元件，請重新安裝。");
  if(IsListening(IPAddress.Parse(address),5000)) throw new IOException("所選網路介面的 5000 埠已被使用。");
  Directory.CreateDirectory(data);
  string config=Path.Combine(data,"lan-test.Caddyfile");
  string subnet=FindSubnet(address);
  string contents="{\n    admin off\n    skip_install_trust\n    auto_https disable_redirects\n}\nhttps://"+address+":5000 {\n    bind "+address+"\n    tls internal\n    @outside not remote_ip "+subnet+" 127.0.0.0/8 ::1\n    respond @outside \"Only the selected local subnet can connect.\" 403\n    reverse_proxy 127.0.0.1:"+backendPort+"\n}\n";
  File.WriteAllText(config,contents,new UTF8Encoding(false));
  string caddyData=Path.Combine(data,"https-test");
  certificatePath=Path.Combine(caddyData,"caddy","pki","authorities","local","root.crt");
  string siteCertificate=Path.Combine(caddyData,"caddy","certificates","local",address,address+".crt");
  var info=new ProcessStartInfo(executable,"run --config \""+config+"\" --adapter caddyfile") {WorkingDirectory=root,UseShellExecute=false,CreateNoWindow=true,RedirectStandardError=true,RedirectStandardOutput=true,StandardErrorEncoding=Encoding.UTF8,StandardOutputEncoding=Encoding.UTF8};
  info.EnvironmentVariables["XDG_DATA_HOME"]=caddyData;
  info.EnvironmentVariables["XDG_CONFIG_HOME"]=Path.Combine(data,"https-config");
  gateway=Process.Start(info);
  gateway.OutputDataReceived+=(sender,e)=>{if(e.Data!=null)Append(e.Data);};
  gateway.ErrorDataReceived+=(sender,e)=>{if(e.Data!=null)Append(e.Data);};
  gateway.BeginOutputReadLine(); gateway.BeginErrorReadLine();
  for(int i=0;i<30;i++) {
   await Task.Delay(1000);
   if(gateway.HasExited) break;
   // Caddy issues this host-specific certificate after loading the listener.
   // Avoid an unbounded ConnectAsync, which can hang on filtered interfaces.
   if(i>=1 && File.Exists(certificatePath) && File.Exists(siteCertificate) && !gateway.HasExited) return;
  }
  if(!gateway.HasExited){gateway.Kill();gateway.WaitForExit(5000);}
  gateway.Dispose(); gateway=null;
  throw new IOException("HTTPS 入口啟動失敗，請檢查 5000 埠及 server.log。");
 }
 static bool IsListening(IPAddress address, int port) {
  foreach(var endpoint in IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners()) {
   if(endpoint.Port==port && (endpoint.Address.Equals(address) || endpoint.Address.Equals(IPAddress.Any) || endpoint.Address.Equals(IPAddress.IPv6Any))) return true;
  }
  return false;
 }
 static string FindSubnet(string address) {
  foreach(var nic in NetworkInterface.GetAllNetworkInterfaces()) {
   foreach(var item in nic.GetIPProperties().UnicastAddresses) {
    if(item.Address.AddressFamily!=AddressFamily.InterNetwork || item.Address.ToString()!=address || item.IPv4Mask==null) continue;
    byte[] ip=item.Address.GetAddressBytes(), mask=item.IPv4Mask.GetAddressBytes(), network=new byte[4];
    int bits=0; bool zero=false;
    for(int i=0;i<4;i++) { network[i]=(byte)(ip[i]&mask[i]); for(int bit=7;bit>=0;bit--) { bool set=(mask[i]&(1<<bit))!=0; if(set && zero) throw new IOException("網路遮罩無效。"); if(set) bits++; else zero=true; } }
    if(bits==0) throw new IOException("無法判定校內網段，請確認網路介面設定。");
    return new IPAddress(network)+"/"+bits;
   }
  }
  throw new IOException("找不到所選位址的網路遮罩。");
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
 void StopServer() { if(gateway!=null) { if(!gateway.HasExited) { gateway.Kill(); gateway.WaitForExit(5000); } gateway.Dispose(); gateway=null; } if(server!=null && !server.HasExited) { server.Kill(); server.WaitForExit(5000); server.Dispose(); server=null; status.Text="伺服器已停止。"; } else status.Text="伺服器未在運行。"; }
 const string ReleaseApi="https://api.github.com/repos/funny4875/scratch3AI_studio/releases/latest";
 WebClient UpdateClient(bool binary) {
  var c=new WebClient(); c.Encoding=Encoding.UTF8; c.Headers.Add("User-Agent","ScratchAIStudio-Updater");
  c.Headers.Add("Accept",binary ? "application/octet-stream" : "application/vnd.github+json"); return c;
 }
 async Task CheckUpdates() {
  bool requested=false;
  try {
   ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
   string info; using(var c=UpdateClient(false)) info=await c.DownloadStringTaskAsync(ReleaseApi);
   var release=new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(info);
   System.Version current, latest;
   string tag=Convert.ToString(release["tag_name"]);
   if(!System.Version.TryParse(Version,out current) || !System.Version.TryParse(tag.TrimStart('v','V'),out latest) || latest<=current) return;
   var assets=release["assets"] as System.Collections.IEnumerable; Dictionary<string,object> asset=null;
   if(assets!=null) foreach(var item in assets) { var candidate=item as Dictionary<string,object>; if(candidate!=null && Convert.ToString(candidate["name"]).EndsWith(".msi",StringComparison.OrdinalIgnoreCase)) { asset=candidate; break; } }
   if(asset==null) throw new Exception("新版沒有 MSI 安裝檔。");
   string digest=asset.ContainsKey("digest") ? Convert.ToString(asset["digest"]) : "";
   if(!System.Text.RegularExpressions.Regex.IsMatch(digest,@"^sha256:[a-fA-F0-9]{64}$")) throw new Exception("新版缺少 SHA-256 摘要，無法安全更新。");
   string address=Convert.ToString(asset["browser_download_url"]); Uri uri;
   if(!Uri.TryCreate(address,UriKind.Absolute,out uri) || uri.Scheme!=Uri.UriSchemeHttps || uri.Host!="github.com" || !uri.AbsolutePath.StartsWith("/funny4875/scratch3AI_studio/releases/download/",StringComparison.Ordinal)) throw new Exception("更新檔位置無效。");
   if(MessageBox.Show(this,"發現新版 "+tag+"。是否下載並安裝？\r\n安裝前將停止目前的伺服器。","版本更新",MessageBoxButtons.YesNo,MessageBoxIcon.Information)!=DialogResult.Yes) return;
   requested=true;
   string updateDir=Path.Combine(data,"updates"); Directory.CreateDirectory(updateDir);
   string file=Path.Combine(updateDir,"ScratchAIStudio-"+latest+".msi"), temp=file+".download";
   try {
    status.Text="正在下載更新，請稍候…";
    using(var c=UpdateClient(true)) { c.DownloadProgressChanged+=(s,e)=>{ if(!IsDisposed) status.Text="正在下載更新："+e.ProgressPercentage+"%"; }; await c.DownloadFileTaskAsync(uri,temp); }
    string actual; using(var sha=SHA256.Create()) using(var stream=File.OpenRead(temp)) actual=BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","");
    if(!actual.Equals(digest.Substring(7),StringComparison.OrdinalIgnoreCase)) throw new Exception("更新檔完整性驗證失敗。");
    if(File.Exists(file)) File.Delete(file); File.Move(temp,file);
    StopServer(); Process.Start(new ProcessStartInfo("msiexec.exe","/i \""+file+"\"") {UseShellExecute=true}); Close();
   } finally { if(File.Exists(temp)) File.Delete(temp); }
  } catch(Exception ex) { Append("更新檢查失敗："+ex.GetType().Name+" "+ex.Message); if(requested && !IsDisposed) MessageBox.Show(this,"更新未完成，請檢查網路或稍後從 GitHub Release 下載。\r\n"+ex.Message,"更新失敗",MessageBoxButtons.OK,MessageBoxIcon.Warning); }
 }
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
