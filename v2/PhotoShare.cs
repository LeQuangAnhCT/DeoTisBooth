using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using QRCoder;
namespace DeoTis;
public record ShareGrant(string OrderId,int OriginalCount,List<Design> Designs,List<CheckoutItem> Checkout);
public static class PhotoShare
{
 public static bool Private(IPAddress? address)
 {
  if(address==null)return false;
  if(address.IsIPv4MappedToIPv6)address=address.MapToIPv4();
  if(IPAddress.IsLoopback(address))return true;
  if(address.AddressFamily!=AddressFamily.InterNetwork)return false;
  var b=address.GetAddressBytes();
  return b[0]==10||b[0]==172&&b[1]>=16&&b[1]<=31||b[0]==192&&b[1]==168;
 }
 public static bool TokenValid(string? value)=>value!=null&&value.Length==64&&value.All(char.IsAsciiHexDigit);
 public static void EnsureToken(ClientData d){if(!TokenValid(d.ShareToken))d.ShareToken=Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();}
 public static string Host(string? master)
 {
  var configured=Environment.GetEnvironmentVariable("DEOTIS_SHARE_HOST");
  if(IPAddress.TryParse(configured,out var explicitIp)&&explicitIp.AddressFamily==AddressFamily.InterNetwork&&Private(explicitIp))return explicitIp.ToString();
  if(Uri.TryCreate(master,UriKind.Absolute,out var uri)&&IPAddress.TryParse(uri.Host,out var ip)&&Private(ip)&&!IPAddress.IsLoopback(ip))
   try{using var socket=new Socket(AddressFamily.InterNetwork,SocketType.Dgram,ProtocolType.Udp);socket.Connect(ip,uri.Port);if(socket.LocalEndPoint is IPEndPoint ep&&Private(ep.Address))return ep.Address.ToString();}catch{}
  try{
   return NetworkInterface.GetAllNetworkInterfaces().Where(n=>n.OperationalStatus==OperationalStatus.Up&&(n.NetworkInterfaceType==NetworkInterfaceType.Ethernet||n.NetworkInterfaceType==NetworkInterfaceType.Wireless80211))
    .SelectMany(n=>n.GetIPProperties().UnicastAddresses).Select(x=>x.Address)
    .FirstOrDefault(x=>x.AddressFamily==AddressFamily.InterNetwork&&Private(x)&&!IPAddress.IsLoopback(x))?.ToString()??"127.0.0.1";
  }catch{return "127.0.0.1";}
 }
 public static string? Url(ClientData d,int port)
 {
  if(d.Active is not {} o||(o.State!="Authorized"&&d.Stage!="Finishing")||!TokenValid(d.ShareToken))return null;
  if(!(o.Snapshot.ShareAfterCapture&&d.Captured>0)&&d.Checkout.Count==0)return null;
  return $"http://{Host(d.Master)}:{port}/share/{d.ShareToken}";
 }
 public static ShareGrant? Grant(ClientData d,string token)
 {
  if(!TokenValid(token))return null;
  if(d.Active is {} o&&(o.State=="Authorized"||d.Stage=="Finishing")&&Rules.Same(d.ShareToken,token)){
   int count=o.Snapshot.ShareAfterCapture?d.Captured:0;
   if(count==0&&d.Checkout.Count==0)return null;
   return new(o.Id,count,d.Designs,d.Checkout);
  }
  var done=d.CompletedSessions.Find(x=>Rules.Same(x.ShareToken,token));
  return done==null?null:new(done.OrderId,done.ShareOriginals?done.Captured:0,done.Designs,done.Checkout);
 }
 public static bool PublicRoute(HttpContext c)
 {
  if(!Private(c.Connection.RemoteIpAddress)||!IPAddress.TryParse(c.Request.Host.Host,out var host)||!Private(host)||!(HttpMethods.IsGet(c.Request.Method)||HttpMethods.IsHead(c.Request.Method)))return false;
  var path=c.Request.Path.Value??"";
  if(path is "/theme.css" or "/styles/tokens.css" or "/styles/base.css" or "/styles/admin.css" or "/styles/guest.css" or "/styles/studio.css" or "/share-live.js")return true;
  var parts=path.Split('/',StringSplitOptions.RemoveEmptyEntries);
  return (parts.Length is 2 or 4||parts.Length==3&&parts[2]=="events")&&parts[0]=="share"&&TokenValid(parts[1]);
 }
 public static byte[] Qr(string url)
 {
  using var data=QRCodeGenerator.GenerateQrCode(url,QRCodeGenerator.ECCLevel.M);
  using var qr=new PngByteQRCode(data);return qr.GetGraphic(6);
 }
 public static string Page(string token,ShareGrant grant)
 {
  var s=new StringBuilder("<!doctype html><html lang='vi'><head><meta charset='utf-8'><meta name='viewport' content='width=device-width,initial-scale=1'><meta name='referrer' content='no-referrer'><title>Ảnh của bạn · DeoTisBooth</title><link rel='stylesheet' href='/theme.css'><script src='/share-live.js' defer></script></head><body class='guestApp sharePage'><main class='surface'><p class='eyebrow'>DEOTISBOOTH / LOCAL GALLERY</p><h1>Ảnh của bạn</h1><p class='muted' id='galleryStatus'>Bản thử nghiệm trong mạng nội bộ. Lưu ảnh về điện thoại. Link chỉ hoạt động khi kết nối được máy phòng chụp.</p>");
  void Item(string relative,string title){
   var url="/share/"+token+"/"+relative;
   s.Append("<article class='surface stack'><img alt='").Append(WebUtility.HtmlEncode(title)).Append("' src='").Append(url).Append("'><b>").Append(WebUtility.HtmlEncode(title)).Append("</b><a class='downloadLink' download href='").Append(url).Append("'>Lưu ảnh</a></article>");
  }
  if(grant.OriginalCount>0){s.Append("<h2>Ảnh đã chụp</h2><div class='autoGrid'>");for(int i=1;i<=grant.OriginalCount;i++)Item("photo/"+i,"Ảnh "+i);s.Append("</div>");}
  if(grant.Checkout.Count>0){s.Append("<h2>Mẫu đã chọn in</h2><div class='autoGrid'>");foreach(var x in grant.Checkout){var d=grant.Designs.Find(d=>d.Id==x.DesignId&&d.Revision==x.Revision);if(d!=null)Item("design/"+d.Id,d.Name);}s.Append("</div>");}
  s.Append("<p><a class='downloadLink' href='/share/").Append(token).Append("'>Làm mới danh sách</a></p></main></body></html>");
  return s.ToString();
 }
}
