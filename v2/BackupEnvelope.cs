using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;
namespace DeoTis;

// Portable encrypted Master database snapshot. Does NOT include media or the
// machine-bound DPAPI LAN identity. Restore is deliberately fresh-folder only.
public static class BackupEnvelope
{
 public const int MaxBytes=128*1024*1024;
 private static readonly byte[] Magic=Encoding.ASCII.GetBytes("DEOTISDB1M");
 public static bool ValidPassphrase(string? value)=>value!=null&&value.Length is >=12 and <=200;
 public static byte[] Seal(byte[] plain,string passphrase){
  if(!ValidPassphrase(passphrase)||plain.Length>MaxBytes)throw new InvalidDataException("Invalid backup parameters");
  var salt=RandomNumberGenerator.GetBytes(16);var nonce=RandomNumberGenerator.GetBytes(12);
  var key=Rfc2898DeriveBytes.Pbkdf2(passphrase,salt,600000,HashAlgorithmName.SHA256,32);
  var output=new byte[Magic.Length+16+12+16+plain.Length];Magic.CopyTo(output,0);salt.CopyTo(output,Magic.Length);nonce.CopyTo(output,Magic.Length+16);
  try{using var aes=new AesGcm(key,16);aes.Encrypt(nonce,plain,output.AsSpan(Magic.Length+44),output.AsSpan(Magic.Length+28,16),Magic);return output;}
  finally{CryptographicOperations.ZeroMemory(key);CryptographicOperations.ZeroMemory(plain);}
 }
 public static byte[] Unseal(byte[] input,string passphrase){
  int header=Magic.Length+44;
  if(!ValidPassphrase(passphrase)||input.Length<=header||input.Length-header>MaxBytes||!input.AsSpan(0,Magic.Length).SequenceEqual(Magic))throw new InvalidDataException("Invalid backup envelope");
  var key=Rfc2898DeriveBytes.Pbkdf2(passphrase,input.AsSpan(Magic.Length,16).ToArray(),600000,HashAlgorithmName.SHA256,32);
  var plain=new byte[input.Length-header];
  try{using var aes=new AesGcm(key,16);aes.Decrypt(input.AsSpan(Magic.Length+16,12),input.AsSpan(header),input.AsSpan(Magic.Length+28,16),plain,Magic);return plain;}
  catch{CryptographicOperations.ZeroMemory(plain);throw;}
  finally{CryptographicOperations.ZeroMemory(key);}
 }
 public static void RestoreMaster(string root,string backupPath,string passphrase){
  root=Path.GetFullPath(root);Directory.CreateDirectory(root);var db=Path.Combine(root,"master.sqlite3");
  using var lease=new FileStream(db+".lock",FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
  if(File.Exists(db)||File.Exists(Path.Combine(root,"master.json"))||File.Exists(db+"-wal")||File.Exists(db+"-shm"))throw new InvalidOperationException("Restore requires an empty data folder");
  if(new FileInfo(backupPath).Length>MaxBytes+64L)throw new InvalidDataException("Backup exceeds preview limit");
  var bytes=Unseal(File.ReadAllBytes(backupPath),passphrase);var tmp=db+".restore-"+Guid.NewGuid().ToString("N");
  try{
   using(var f=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){f.Write(bytes);f.Flush(true);}
   using(var con=new SqliteConnection(new SqliteConnectionStringBuilder{DataSource=tmp,Mode=SqliteOpenMode.ReadOnly,Pooling=false}.ToString())){
    con.Open();using var cmd=con.CreateCommand();cmd.CommandText="PRAGMA integrity_check";if(!Equals(cmd.ExecuteScalar(),"ok"))throw new InvalidDataException("SQLite integrity check failed");
    cmd.CommandText="PRAGMA user_version";if(Convert.ToInt32(cmd.ExecuteScalar())!=1)throw new InvalidDataException("Unsupported schema");
    cmd.CommandText="SELECT payload FROM app_state WHERE id=1";
    var data=JsonSerializer.Deserialize<MasterData>((string?)cmd.ExecuteScalar()??"",new JsonSerializerOptions(JsonSerializerDefaults.Web));
    if(data==null||data.Rooms==null||data.Orders==null||string.IsNullOrEmpty(data.Hash))throw new InvalidDataException("Not an initialized Master backup");
   }
   File.Move(tmp,db,false);
  }finally{CryptographicOperations.ZeroMemory(bytes);foreach(var f in new[]{tmp,tmp+"-wal",tmp+"-shm",tmp+"-journal"})try{File.Delete(f);}catch{}}
 }
}
