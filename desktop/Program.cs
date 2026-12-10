using System.Diagnostics;
using System.Security.Cryptography;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace DeoTisBooth.Desktop;
internal static class Program
{
 [STAThread]
 static void Main(){
  ApplicationConfiguration.Initialize();
  var role=Path.GetFileNameWithoutExtension(Environment.ProcessPath??"").EndsWith("Client",StringComparison.OrdinalIgnoreCase)?"Client":"Master";
  using var mutex=new Mutex(true,@"Local\DeoTisBooth."+role,out bool first);
  if(!first){MessageBox.Show(role+" đang chạy.","DeoTisBooth");return;}
  Application.Run(new BoothWindow(role));
 }
}
internal sealed class BoothWindow:Form
{
 readonly string role,root; readonly Uri address;
 readonly WebView2 view=new(){Dock=DockStyle.Fill,Visible=false};
 readonly Label status=new(){Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleCenter,Text="Đang khởi động DeoTisBooth...",ForeColor=Color.FromArgb(150,115,53),Font=new Font("Segoe UI",16),BackColor=Color.White};
 readonly CancellationTokenSource stop=new();
 readonly object logGate=new();
 Process? server; bool closing,ready,full;
 Rectangle oldBounds; FormWindowState oldState;
 public BoothWindow(string role){
  this.role=role;root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"DeoTisBooth",role);
  address=new Uri("http://127.0.0.1:"+(role=="Master"?5080:5081)+"/");
  Text="DeoTisBooth — "+(role=="Master"?"Admin Master":"Guest Client");
  StartPosition=FormStartPosition.CenterScreen;MinimumSize=new Size(760,540);Size=new Size(1200,800);BackColor=Color.White;
  Controls.Add(view);Controls.Add(status);Shown+=async(_,_)=>await StartAsync();
  FormClosing+=(_,e)=>{
   if(ready&&role=="Master"&&e.CloseReason==CloseReason.UserClosing&&MessageBox.Show("Đóng Master sẽ ngắt kết nối điều phối. Tiếp tục?",Text,MessageBoxButtons.YesNo)!=DialogResult.Yes){e.Cancel=true;return;}
   closing=true;stop.Cancel();StopServer();
  };
 }
 void Log(string? line){if(line==null)return;try{lock(logGate)File.AppendAllText(Path.Combine(root,"desktop.log"),DateTime.Now.ToString("s")+" "+line+Environment.NewLine);}catch{}}
 void StopServer(){try{if(server!=null&&!server.HasExited){server.Kill(true);server.WaitForExit(2000);}}catch{}}
 void ToggleFull(){
  if(!full){oldBounds=Bounds;oldState=WindowState;WindowState=FormWindowState.Normal;FormBorderStyle=FormBorderStyle.None;Bounds=Screen.FromControl(this).Bounds;full=true;}
  else{FormBorderStyle=FormBorderStyle.Sizable;Bounds=oldBounds;WindowState=oldState;full=false;}
 }
 async Task StartAsync(){
  try{
   Directory.CreateDirectory(root);
   try{_=CoreWebView2Environment.GetAvailableBrowserVersionString();}catch{throw new InvalidOperationException("Thiếu WebView2 Runtime. Cài Microsoft Edge WebView2 Runtime rồi mở lại.");}
   var exe=Path.Combine(AppContext.BaseDirectory,"server","DeoTisBooth-"+role+".exe");
   if(!File.Exists(exe))throw new FileNotFoundException("Thiếu backend. Hãy giải nén toàn bộ ZIP.");
   var nonce=Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
   var psi=new ProcessStartInfo(exe){WorkingDirectory=Path.GetDirectoryName(exe)!,UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
   psi.Environment["DEOTIS_MODE"]=role.ToLowerInvariant();psi.Environment["DEOTIS_PORT"]=address.Port.ToString();psi.Environment["DEOTIS_DATA"]=root;
   psi.Environment["DEOTIS_NO_BROWSER"]="1";psi.Environment["DEOTIS_DESKTOP_NONCE"]=nonce;psi.Environment["DEOTIS_DESKTOP_PARENT"]=Environment.ProcessId.ToString();
   server=new Process{StartInfo=psi,EnableRaisingEvents=true};
   server.OutputDataReceived+=(_,e)=>Log(e.Data);server.ErrorDataReceived+=(_,e)=>Log(e.Data);
   server.Exited+=(_,_)=>{if(!closing&&ready)try{BeginInvoke(new Action(()=>{ready=false;view.Visible=false;status.Visible=true;status.BringToFront();status.Text="Backend đã dừng. Đóng và mở lại ứng dụng.";}));}catch{}};
   if(!server.Start())throw new InvalidOperationException("Không thể chạy backend.");
   server.BeginOutputReadLine();server.BeginErrorReadLine();
   using var http=new HttpClient(new HttpClientHandler{UseProxy=false,AllowAutoRedirect=false}){Timeout=TimeSpan.FromSeconds(2)};
   bool alive=false;
   for(int i=0;i<60;i++){
    stop.Token.ThrowIfCancellationRequested();
    if(server.HasExited)throw new InvalidOperationException("Backend không chạy được. Kiểm tra bản cũ còn chiếm cổng "+address.Port+".");
    try{if(await http.GetStringAsync(new Uri(address,"api/desktop/ready"),stop.Token)==nonce){alive=true;break;}}catch(HttpRequestException){}catch(TaskCanceledException)when(!stop.IsCancellationRequested){}
    await Task.Delay(250,stop.Token);
   }
   if(!alive)throw new TimeoutException("Backend không phản hồi.");
   var env=await CoreWebView2Environment.CreateAsync(null,Path.Combine(root,"WebView2"));if(closing)return;
   await view.EnsureCoreWebView2Async(env);if(closing)return;
   var core=view.CoreWebView2;core.Settings.AreDevToolsEnabled=false;core.Settings.AreDefaultContextMenusEnabled=false;core.Settings.IsStatusBarEnabled=false;
   core.NavigationStarting+=(_,e)=>{if(!Uri.TryCreate(e.Uri,UriKind.Absolute,out var u)||u.Scheme!=address.Scheme||u.Host!=address.Host||u.Port!=address.Port)e.Cancel=true;};
   core.NewWindowRequested+=(_,e)=>e.Handled=true;
   core.WebMessageReceived+=(_,e)=>{if(role=="Client"&&Uri.TryCreate(e.Source,UriKind.Absolute,out var u)&&u.Authority==address.Authority&&u.Scheme==address.Scheme){try{if(e.TryGetWebMessageAsString()=="fullscreen")ToggleFull();}catch{}}};
   core.NavigationCompleted+=(_,e)=>{if(closing)return;if(e.IsSuccess){ready=true;status.Visible=false;view.Visible=true;view.BringToFront();}else{status.Text="Không tải được giao diện. Hãy mở lại ứng dụng.";StopServer();}};
   core.Navigate(address.ToString());
  }catch(OperationCanceledException)when(closing){}catch(Exception e){Log(e.ToString());StopServer();if(!closing){status.Text=e.Message+"\n\nNhật ký: "+Path.Combine(root,"desktop.log");status.Visible=true;}}
 }
 protected override void Dispose(bool disposing){if(disposing){closing=true;StopServer();server?.Dispose();stop.Dispose();}base.Dispose(disposing);}
}
