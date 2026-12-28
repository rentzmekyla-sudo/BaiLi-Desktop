using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Security.Cryptography;
using System.Text;
namespace CodexDragonPet;

internal record Quiz(string Category,int Weight,string Prompt,string Expected)
{
    public bool Pass(string a)
    {
        if(Category!="JSON") return a.Trim()==Expected;
        try {
            using var doc=JsonDocument.Parse(a);
            var obj=doc.RootElement;
            return obj.ValueKind==JsonValueKind.Object && obj.EnumerateObject().Count()==2 &&
                JsonNode.DeepEquals(JsonNode.Parse(a),JsonNode.Parse(Expected));
        } catch {return false;}
    }
    public static List<Quiz> Make(int depth)
    {
        var list=new List<Quiz>();
        for(int k=0;k<depth;k++){
            int n=6+k;
            int Count(int mask,int prev){
                if(mask==(1<<n)-1)return 1;
                int ways=0;
                for(int i=0;i<n;i++){
                    if((mask&(1<<i))!=0 || Math.Abs(i-prev)==1 || (i==2&&(mask&1)==0))continue;
                    ways+=Count(mask|(1<<i),i);
                }
                return ways;
            }
            list.Add(new("逻辑",20,$"将 1 至 {n} 每个整数各用一次排成一行，1 在 3 左侧，任意相邻两项的差的绝对值不能等于 1。有几种排列？只输出十进制整数。",Count(0,-5).ToString()));
            int m=137+k*74;
            var sum=Enumerable.Range(1,m).Where(i=>(i%3==0)^(i%5==0)).Sum(i=>i*i);
            list.Add(new("数学",15,$"1 到 {m}（含）中，能被 3 或 5 整除但不能同时被两者整除的整数，其平方和是多少？只输出十进制整数。",sum.ToString()));
            int a=2,b=5;
            for(int i=1;i<=8+k*3;i++) (a,b)=(b,(a+2*b+i)%97);
            list.Add(new("代码推演",20,$"只输出下面 Python 3 的打印结果：\na,b=2,5\nfor i in range(1,{9+k*3}):\n    a,b=b,(a+2*b+i)%97\nprint(a*100+b)",(a*100+b).ToString()));
            int lines=new[]{120,420,1100}[k];
            var ids=new[]{lines/8,lines/2,lines-17};
            string Value(int i)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"lab-v1-{i}-{k}")))[..6];
            var records=string.Join("\n",Enumerable.Range(1,lines).Select(i=>$"{i}:{Value(i)}"));
            list.Add(new("长文检索",15,$"下列每行是编号:值。\n{records}\n按顺序提取编号 {string.Join(",",ids)} 的值，半角逗号连接，仅输出结果。",string.Join(",",ids.Select(Value))));
            string src=new[]{"a9BBC4d3Eaa","774bBzZb1kK","aAcX9xx07BzBA"}[k];
            list.Add(new("指令",15,$"处理 {src} ：删除数字，转大写，按首次出现顺序去重，再倒序，用半角短横线连接。只输出结果。",string.Join("-",src.Where(char.IsLetter).Select(char.ToUpperInvariant).Distinct().Reverse())));
            list.Add(new("中文",10,new[]{"并非所有报名者都未到场。能否确定至少一人到了？只答能或不能。","除小李外，没有人没交作业。能否确定小王交了？已知两人都在本班。只答能或不能。","若获奖就会收到通知。小吴收到通知，能否确定他获奖？只答能或不能。"}[k],k==2?"不能":"能"));
            list.Add(new("JSON",5,$"只输出 JSON 对象：字段 ids 是 [{k+5},2,2,1] 去重升序后的整数数组；字段 active 是布尔假。禁止其他字段和代码围栏。","{\"ids\":[1,2,"+(k+5)+"],\"active\":false}"));
        }
        return list;
    }
}
internal static class LabHistory
{
    internal record Entry(string Id,string Name,DateTime At,double Score,string Detail);
    static string FileName=>Path.Combine(PetPrefs.GetDataDir(),"lab-v1.json");
    static List<Entry> Read()=>File.Exists(FileName)?JsonSerializer.Deserialize<List<Entry>>(File.ReadAllText(FileName))??new():new();
    public static string ListRecent(){
        try{
            var entries=Read();
            return entries.Count==0?"还没有完整的测智记录。":string.Join("\n\n",entries.TakeLast(50).Reverse().Select(e=>$"{e.At:yyyy-MM-dd HH:mm}  {e.Name}  {e.Score:0.#} 分\n{e.Detail}"));
        }catch{return "历史记录无法读取。";}
    }
    public static string Save(string id,string name,double score,string detail){
        try{
            var history=Read();
            var prior=history.LastOrDefault(e=>e.Id==id);
            history.Add(new(id,name,DateTime.Now,score,detail));
            Directory.CreateDirectory(Path.GetDirectoryName(FileName)!);
            File.WriteAllText(FileName+".tmp",JsonSerializer.Serialize(history.TakeLast(500)));
            File.Move(FileName+".tmp",FileName,true);
            if(prior==null)return "首次完整测试";
            var delta=score-prior.Score;
            return $"上次 {prior.Score:0.#} 分 · 变化 {delta:+0.#;-0.#;0} 分"+(delta<0?"，建议复测":"");
        }catch{return "历史未保存";}
    }
}
