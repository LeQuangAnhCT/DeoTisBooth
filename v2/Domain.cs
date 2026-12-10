using System.Security.Cryptography;
using System.Text.Json;
namespace DeoTis;
public record GuestTheme(string Title="Make a memory.",string Background="#FFFFFF",string Image="",int Seconds=3,int Shots=3,int Price=0,int Version=1);
public record PublishRequest(string Target,string Title,string Background,string Image,int Seconds,int Shots,int Price);
public record PairRequest(string Master,string Room,string Key);
public record Heartbeat(string State,int AppliedVersion);
public record OrderRequest(string Id,int Version);
public record LoginRequest(string Password);
public sealed class Room {
 public string Id {get;set;}="";
 public string Key {get;set;}=Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
 public GuestTheme Theme {get;set;}=new();
 public DateTimeOffset? Seen {get;set;}
 public string State {get;set;}="Idle";
 public int AppliedVersion {get;set;}
}
public sealed class Order {
 public string Id {get;set;}="";
 public string Room {get;set;}="";
 public int Price {get;set;}
 public int Version {get;set;}
 public GuestTheme Snapshot {get;set;}=new();
 public string State {get;set;}="Pending";
 public DateTimeOffset Created {get;set;}=DateTimeOffset.UtcNow;
}
public sealed class MasterData {
 public string Salt {get;set;}="";
 public string Hash {get;set;}="";
 public List<Room> Rooms {get;set;}=[new(){Id="01"},new(){Id="02"}];
 public List<Order> Orders {get;set;}=[];
}
public sealed class ClientData {
 public string Master {get;set;}="";
 public string Room {get;set;}="";
 public string Key {get;set;}="";
 public GuestTheme Theme {get;set;}=new();
 public Order? Active {get;set;}
 public string Stage {get;set;}="Idle";
}
public static class Rules {
 public static bool Same(string a,string b)=>CryptographicOperations.FixedTimeEquals(System.Text.Encoding.UTF8.GetBytes(a),System.Text.Encoding.UTF8.GetBytes(b));
 public static string PasswordHash(string password,string salt)=>Convert.ToHexString(Rfc2898DeriveBytes.Pbkdf2(password,Convert.FromHexString(salt),600000,HashAlgorithmName.SHA256,32));
 public static bool ValidTheme(PublishRequest x)=>x.Title.Length is >0 and <=100 && System.Text.RegularExpressions.Regex.IsMatch(x.Background,"^#[0-9a-fA-F]{6}$") && x.Seconds is >=1 and <=15 && x.Shots is >=1 and <=4 && x.Price is >=0 and <=10000000 && (x.Image=="" || ValidImage(x.Image));
 static bool ValidImage(string image){
  if(image.Length>2800000)return false;
  var split=image.IndexOf(','); if(split<0)return false;
  var kind=image[..split]; if(kind!="data:image/png;base64" && kind!="data:image/jpeg;base64")return false;
  try{var b=Convert.FromBase64String(image[(split+1)..]);return b.Length<=2000000 && (kind.Contains("png")?b.Length>=8 && b.AsSpan(0,8).SequenceEqual(new byte[]{137,80,78,71,13,10,26,10}):b.Length>=3 && b[0]==255 && b[1]==216 && b[2]==255);}catch{return false;}
 }
 public static bool Online(Room room)=>room.Seen is {} seen && DateTimeOffset.UtcNow-seen<TimeSpan.FromSeconds(15);
}
