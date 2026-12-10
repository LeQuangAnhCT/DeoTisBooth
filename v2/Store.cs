using System.Text.Json;
namespace DeoTis;
public sealed class Store<T> where T:class,new() {
 readonly string path; readonly object gate=new(); T value;
 static readonly JsonSerializerOptions Json=new(JsonSerializerDefaults.Web);
 public Store(string path){this.path=path;Directory.CreateDirectory(Path.GetDirectoryName(path)!);value=File.Exists(path)?JsonSerializer.Deserialize<T>(File.ReadAllText(path),Json)??throw new InvalidDataException("Invalid database"):new T();if(!File.Exists(path))Save();}
 void Save(){var tmp=path+".tmp";using(var f=new FileStream(tmp,FileMode.Create,FileAccess.Write,FileShare.None)){JsonSerializer.Serialize(f,value,Json);f.Flush(true);}File.Move(tmp,path,true);}
 public R Read<R>(Func<T,R> action){lock(gate)return action(Clone(value));}
 public R Write<R>(Func<T,R> action){lock(gate){var old=value;value=Clone(old);try{var result=action(value);Save();return result;}catch{value=old;throw;}}}
 static T Clone(T x)=>JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(x,Json),Json)!;
}
