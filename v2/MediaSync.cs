using System.Security.Cryptography;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
namespace DeoTis;
public record MediaItem(string Key,long Bytes,string Sha256,bool Selected);
public record MediaManifest(MediaItem[] Files);
public sealed class SessionMedia
{
 public string OrderId {get;set;}="";
 public MediaItem[] Files {get;set;}=[];
 public List<string> Uploaded {get;set;}=[];
}
public static class MediaSync
{
 public const int MaxBytes=25*1024*1024;
 public static bool ValidKey(string? key)=>key!=null&&Regex.IsMatch(key,@"\A(?:photo-(?:[1-9]|1[0-2])|design-[a-f0-9]{32}-[1-9][0-9]{0,6})\z");
 public static string Destination(string root,string order,string key)
 {
  if(!Guid.TryParse(order,out var id)||!ValidKey(key))throw new InvalidDataException("Invalid media ID");
  return Path.Combine(root,"media",id.ToString("N"),key+".jpg");
 }
 public static bool Valid(Order o,MediaManifest m)
 {
  if(m.Files==null||m.Files.Length is <2 or >22||m.Files.Any(x=>x==null||!ValidKey(x.Key)||x.Bytes is <4 or >MaxBytes||x.Sha256==null||x.Sha256.Length!=64||!x.Sha256.All(char.IsAsciiHexDigit))||m.Files.Select(x=>x.Key).Distinct().Count()!=m.Files.Length)return false;
  var photos=m.Files.Where(x=>x.Key.StartsWith("photo-")).ToArray();var designs=m.Files.Where(x=>x.Key.StartsWith("design-")).ToArray();
  int count=o.Snapshot.Shots+o.RetakeCount;
  return photos.Length==count&&Enumerable.Range(1,count).All(i=>photos.Any(x=>x.Key=="photo-"+i&&!x.Selected))&&designs.Length>=1&&designs.Length<=o.MaxDesigns&&designs.Any(x=>x.Selected)&&designs.Count(x=>x.Selected)<=o.IncludedPrints;
 }
 public static string Digest(byte[] bytes)=>Convert.ToHexString(SHA256.HashData(bytes));
 public static MediaManifest Build(string root,CompletedSession session)
 {
  var folder=DemoCamera.Folder(root,session.OrderId);
  var files=new List<MediaItem>();
  void Add(string file,bool selected){
   var info=new FileInfo(file);if(!info.Exists||info.Length is <4 or >MaxBytes)throw new InvalidDataException("Missing or oversized photo");
   using var input=File.OpenRead(file);files.Add(new(Path.GetFileNameWithoutExtension(file),info.Length,Convert.ToHexString(SHA256.HashData(input)),selected));
  }
  for(int i=1;i<=session.Captured;i++)Add(Path.Combine(folder,$"photo-{i}.jpg"),false);
  foreach(var design in session.Designs)Add(Studio.FileName(folder,design),session.Checkout.Any(x=>x.DesignId==design.Id&&x.Revision==design.Revision));
  return new(files.ToArray());
 }
 public static async Task<bool> Send(ClientData d,CompletedSession session,string root,CancellationToken ct)
 {
  try{
   var manifest=Build(root,session);
   using var http=d.Master.StartsWith("https://",StringComparison.OrdinalIgnoreCase)?LanIdentity.PinnedClient(d.Fingerprint):new HttpClient(new HttpClientHandler{AllowAutoRedirect=false,UseProxy=false});
   http.Timeout=TimeSpan.FromSeconds(40);
   http.DefaultRequestHeaders.Add("X-Room",d.Room);http.DefaultRequestHeaders.Add("X-Device-Key",d.Key);
   var url=d.Master.TrimEnd('/')+"/api/device/media/"+session.OrderId;
   using var response=await http.PostAsJsonAsync(url,manifest,ct);
   if(!response.IsSuccessStatusCode)return false;
   var status=await response.Content.ReadFromJsonAsync<SessionMedia>(cancellationToken:ct);if(status==null)return false;
   foreach(var file in manifest.Files.Where(x=>!status.Uploaded.Contains(x.Key))){
    await using var input=File.OpenRead(Path.Combine(DemoCamera.Folder(root,session.OrderId),file.Key+".jpg"));
    using var content=new StreamContent(input);content.Headers.ContentType=new("image/jpeg");content.Headers.ContentLength=file.Bytes;
    using var upload=await http.PostAsync(url+"/"+file.Key,content,ct);if(!upload.IsSuccessStatusCode)return false;
   }
   return true;
  }catch(OperationCanceledException)when(ct.IsCancellationRequested){return false;}catch{return false;}
 }
}
