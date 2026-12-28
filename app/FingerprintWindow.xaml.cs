using System.Windows;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Diagnostics;
using C=System.Windows.Controls;
namespace CodexDragonPet;

public partial class FingerprintWindow : Window
{
    const string DefaultPrompt="甲、乙、丙三人分别拿红、蓝、绿三张不同的卡。甲不拿红，乙拿绿。请只输出一个 JSON 对象，键为甲、乙、丙，值为对应颜色。";
    static readonly HttpClient Http=new(new HttpClientHandler {AllowAutoRedirect=false, UseCookies=false}) {Timeout=TimeSpan.FromSeconds(150),MaxResponseContentBufferSize=4194304};
    record Row(C.CheckBox Check,C.TextBox Url,C.PasswordBox Key,C.ComboBox Api);
    readonly List<Row> rows=new();
    CancellationTokenSource? cancel;
    int serial;
    readonly LabAccounts vault=new(System.IO.Path.Combine(PetPrefs.GetDataDir(),"lab-accounts.dpapi"));

    bool SaveAccounts()
    {
        try {
            vault.Save(Remember.IsChecked==true
                ? rows.Select(r=>new LabAccount(r.Url.Text.Trim(),r.Key.Password.Trim(),r.Api.SelectedIndex==1,r.Check.IsChecked==true)).ToArray()
                : []);
            return true;
        } catch {
            System.Windows.MessageBox.Show(this,"账号记录无法更新，原有记录可能仍保留。请检查数据目录写入权限。","白璃 · 模型实验室");
            return false;
        }
    }
    public static void Open()
    {
        var w=System.Windows.Application.Current.Windows.OfType<FingerprintWindow>().FirstOrDefault() ?? new FingerprintWindow();
        w.Show();
        if(w.WindowState==WindowState.Minimized)w.WindowState=WindowState.Normal;
        w.Activate();
    }
    public FingerprintWindow()
    {
        InitializeComponent();
        Prompt.Text=DefaultPrompt;
        SwitchMode(this,new RoutedEventArgs());
        try {
            foreach(var account in vault.Load())
                AddRow(account.Url,account.Selected,account.Key,account.Responses);
            Remember.IsChecked=rows.Count>0;
        } catch {
            Status.Text="无法读取已保存账号，请重新填写并勾选记住账号以替换记录。";
        }
        if(rows.Count==0){
            AddRow("",true);
        }
        Remember.Click+=(_,_)=>{
            if(!SaveAccounts())Remember.IsChecked=Remember.IsChecked!=true;
            else Status.Text=Remember.IsChecked==true?"已加密保存，开始测试或关闭窗口时会更新。":"已删除保存的账号，当前输入仅本次有效。";
        };
        Closing+=(_,_)=>{if(Remember.IsChecked==true)SaveAccounts();};
        Closed+=(_,_)=>{cancel?.Cancel();foreach(var row in rows)row.Key.Clear();};
    }
    void Add(object sender,RoutedEventArgs e)=>AddRow("",true);
    void AddRow(string url,bool chosen,string password="",bool responses=false)
    {
        if(rows.Count>=6){Status.Text="最多添加 6 个账号。";return;}
        var panel=new C.DockPanel{Margin=new Thickness(0,5,0,3)};
        var check=new C.CheckBox{Content=$"账号 {++serial}",Width=88,IsChecked=chosen,VerticalAlignment=VerticalAlignment.Center};
        var addr=new C.TextBox{Text=url,ToolTip="服务商 Base URL，通常以 /v1 结尾"};
        var key=new C.PasswordBox{Width=155,Padding=new Thickness(5),ToolTip="API Key"};
        var api=new C.ComboBox{ItemsSource=new[]{"Chat Completions","Responses"},SelectedIndex=0,Width=155,Margin=new Thickness(8,0,8,0)};
        api.SelectedIndex=responses?1:0;
        key.Password=password;
        addr.TextChanged+=(_,_)=>{
            if(key.Password.Length==0)return;
            key.Clear();
            Status.Text="地址已更改，请重新输入对应的 Key。";
        };
        var del=new C.Button{Content="移除",Style=(Style)FindResource("PillBtn"),Margin=new Thickness(8,0,0,0)};
        var row=new Row(check,addr,key,api);
        del.Click+=(_,_)=>{key.Clear();rows.Remove(row);Rows.Children.Remove(panel);if(Remember.IsChecked==true)SaveAccounts();};
        panel.Children.Add(check);
        foreach(var item in new FrameworkElement[]{del,key,new C.TextBlock{Text="  Key  ",VerticalAlignment=VerticalAlignment.Center},api})
        {C.DockPanel.SetDock(item,C.Dock.Right);panel.Children.Add(item);}
        panel.Children.Add(addr);
        rows.Add(row);Rows.Children.Add(panel);
    }
    void Reset(object sender,RoutedEventArgs e)=>Prompt.Text=DefaultPrompt;
    void Copy(object sender,RoutedEventArgs e)
    {
        try {System.Windows.Clipboard.SetText(Results.Text);Status.Text="结果已复制。";} catch {Status.Text="剪贴板忙，请重试。";}
    }
    internal static (string model,string fp,string answer,string tokens) Parse(JsonElement root)
    {
        static string Field(JsonElement obj,string name)=>obj.TryGetProperty(name,out var v)&&v.ValueKind==JsonValueKind.String?v.GetString()??"":"";
        var fp=Field(root,"system_fingerprint");
        var model=Field(root,"model");
        var answer=Field(root,"output_text");
        if(root.TryGetProperty("choices",out var choices)&&choices.GetArrayLength()>0&&choices[0].TryGetProperty("message",out var msg))
            answer=Field(msg,"content");
        if(answer=="" && root.TryGetProperty("output",out var output))
            foreach(var item in output.EnumerateArray())
                if(item.TryGetProperty("content",out var content)&&content.ValueKind==JsonValueKind.Array)
                    foreach(var part in content.EnumerateArray())if(Field(part,"type")=="output_text")answer+=Field(part,"text");
        var tokens=root.TryGetProperty("usage",out var u)&&u.ValueKind==JsonValueKind.Object&&u.TryGetProperty("total_tokens",out var n)&&n.ValueKind==JsonValueKind.Number?n.ToString():"—";
        return (model,fp,answer,tokens);
    }
    void SwitchMode(object sender,RoutedEventArgs e){
        if(ProbeHint!=null)ProbeHint.Visibility=Mode.SelectedIndex==4?Visibility.Visible:Visibility.Collapsed;
        if(Weights!=null)Weights.Visibility=Mode.SelectedIndex==4?Visibility.Collapsed:Visibility.Visible;
        if(Custom!=null)Custom.Visibility=Mode.SelectedIndex==0?Visibility.Visible:Visibility.Collapsed;
    }
    void ShowHistory(object sender,RoutedEventArgs e){
        new Window{Title="白璃 · 最近 50 条完整测智记录",Width=740,Height=500,Owner=this,WindowStartupLocation=WindowStartupLocation.CenterOwner,
          Content=new C.TextBox{Text=LabHistory.ListRecent(),IsReadOnly=true,TextWrapping=TextWrapping.Wrap,Padding=new Thickness(20),VerticalScrollBarVisibility=C.ScrollBarVisibility.Auto}}.ShowDialog();
    }
    async void Run(object sender,RoutedEventArgs e)
    {
        if(cancel!=null){cancel.Cancel();return;}
        var model=Model.Text.Trim();var prompt=Prompt.Text.Trim();
        var selected=rows.Where(x=>x.Check.IsChecked==true).ToArray();
        if(selected.Length==0||model==""||(Mode.SelectedIndex==0&&prompt=="")){Status.Text="请选择账号并填写模型和提示词。";return;}
        bool behavior=Mode.SelectedIndex==4;
        int depth=behavior?0:Mode.SelectedIndex;
        var questions=Quiz.Make(depth);
        int rounds=Rounds.SelectedIndex+1;
        var jobs=new List<(string label,Uri uri,string key,bool responses,int account,Quiz? quiz,int sample)>();
        var scores=new List<(int account,Quiz quiz,bool pass,double seconds)>();
        var errors=new HashSet<int>();
        int index=0;
        foreach(var row in selected)
        {
            var key=row.Key.Password.Trim();var responses=row.Api.SelectedIndex==1;
            if(!Uri.TryCreate(row.Url.Text.Trim(),UriKind.Absolute,out var uri)||uri.Scheme!="https"||uri.UserInfo+uri.Query+uri.Fragment!=""||key=="")
            {Status.Text=$"{row.Check.Content}：请检查 HTTPS 地址和 Key。";return;}
            var path=uri.AbsoluteUri.TrimEnd('/')+(responses?"/responses":"/chat/completions");
            for(int i=1;i<=rounds;i++)
                if(behavior){
                    for(int j=0;j<3;j++)
                        jobs.Add(($"{row.Check.Content} · {uri.Host} · 第 {i} 轮 · 样本 {j+1}",new Uri(path),key,responses,index,null,3*(i-1)+j));
                }else foreach(var q in questions.Cast<Quiz?>().DefaultIfEmpty())
                    jobs.Add(($"{row.Check.Content} · {uri.Host} · 第 {i} 轮 · {q?.Category}",new Uri(path),key,responses,index,q,-1));
            index++;
        }
        var effort=Effort.Text;
        if(depth>0 && System.Windows.MessageBox.Show(this,$"{selected.Length} 个账号 × {rounds} 轮 × {questions.Count} 题 = {jobs.Count} 次请求。包含长文本，按服务商实际用量计费。继续吗？","确认测智",MessageBoxButton.OKCancel,MessageBoxImage.Question)!=MessageBoxResult.OK)return;
        if(behavior && System.Windows.MessageBox.Show(this,$"{selected.Length} 个账号 × {rounds} 轮 × 3 份样本 = {jobs.Count} 次请求，按接口实际用量计费。继续吗？","确认行为指纹检测",MessageBoxButton.OKCancel,MessageBoxImage.Question)!=MessageBoxResult.OK)return;
        var samples=new string?[selected.Length,rounds*3];
        DubiasRunner.Probe[] probes=[];
        if(Remember.IsChecked==true)SaveAccounts();
        Mode.IsEnabled=false;
        Heading.Text="测试结果";
        using var source=new CancellationTokenSource();
        using var gate=new SemaphoreSlim(Parallelism.SelectedIndex+1);
        cancel=source;Inputs.IsEnabled=false;Go.Content="停止测试";Results.Clear();
        var list=new List<string>();int completed=0,valid=0;
        Status.Text=$"请求中 0 / {jobs.Count}";
        try {
            if(behavior)probes=await DubiasRunner.Run<DubiasRunner.Probe[]>(rounds,source.Token);
            await Task.WhenAll(jobs.Select(async job=>{
                await gate.WaitAsync(source.Token);
                var timer=Stopwatch.StartNew();
                var taskPrompt=behavior?probes[job.sample].prompt:job.quiz?.Prompt??prompt;
                bool got=false;
                string result;
                try {
                    var body=new Dictionary<string,object>{{"model",model},{"stream",false}};
                    if(job.responses)body["input"]=taskPrompt;
                    else body["messages"]=new[]{new{role="user",content=taskPrompt}};
                    if(Effort.SelectedIndex>0){
                        if(job.responses)body["reasoning"]=new{effort};
                        else body["reasoning_effort"]=effort;
                    }
                    using var req=new HttpRequestMessage(HttpMethod.Post,job.uri){Content=JsonContent.Create(body)};
                    req.Headers.Authorization=new("Bearer",job.key);
                    using var res=await Http.SendAsync(req,source.Token);
                    if(!res.IsSuccessStatusCode)result=$"HTTP {(int)res.StatusCode} · 请核对接口、模型、额度和参数";
                    else {
                        using var doc=JsonDocument.Parse(await res.Content.ReadAsStringAsync(source.Token));
                        var r=Parse(doc.RootElement);
                        if(!string.IsNullOrWhiteSpace(r.answer)){valid++;got=true;if(behavior)samples[job.account,job.sample]=r.answer;}
                        if(!string.IsNullOrWhiteSpace(r.fp))list.Add(r.fp);
                        result=$"返回模型：{(r.model==""?"未提供":r.model)} · {r.tokens} Token\n系统指纹：{(r.fp==""?"接口未提供":r.fp)}\n{(r.answer==""?"未返回可显示的文本":r.answer)}";
                        if(job.quiz is Quiz q && got){
                            bool pass=q.Pass(r.answer);
                            scores.Add((job.account,q,pass,timer.Elapsed.TotalSeconds));
                            result=(pass?"✓ 通过":"✗ 未通过 · 参考答案 "+q.Expected)+"\n"+result;
                        }
                    }
                }
                catch(OperationCanceledException){result=source.IsCancellationRequested?"已取消":"请求超时";}
                catch(HttpRequestException){result="请求失败，请检查网络和服务地址。";}
                catch(Exception){result="无法解析响应，请检查接口格式。";}
                finally {gate.Release();}
                if(!got)errors.Add(job.account);
                foreach(var j in jobs)result=result.Replace(j.key,"[已隐藏]");
                Results.AppendText($"{job.label} · {timer.Elapsed.TotalSeconds:0.00} 秒\n{result}\n\n");
                Status.Text=$"已完成 {++completed} / {jobs.Count}";
            }));
            if(behavior){
                source.Token.ThrowIfCancellationRequested();
                Status.Text="正在本机匹配指纹…";
                var groups=jobs.GroupBy(j=>(j.account,round:j.sample/3)).ToArray();
                var batch=groups.Select(g=>g.Where(j=>samples[j.account,j.sample]!=null)
                    .Select(j=>new{text=samples[j.account,j.sample],probes[j.sample].expected_count}).ToArray()).ToArray();
                var reports=await DubiasRunner.Run<string[]>(batch,source.Token);
                Heading.Text="Dubias · 库内相似度排名，不能确认身份";
                Results.Text=string.Join("\n\n",groups.Select((g,i)=>
                    $"{selected[g.Key.account].Check.Content} · {g.First().uri.Host} · {model} · 第 {g.Key.round+1} 轮\n{reports[i]}"))+"\n\n采样明细\n"+Results.Text;
                _ = Dispatcher.BeginInvoke(new Action(()=>Heading.BringIntoView()));
            }
        } catch(Exception) when(source.IsCancellationRequested){}
        catch(Exception) when(behavior){
            Heading.Text="行为指纹分析失败";
            Results.Text="请检查 Node.js 22+ 和本地 Dubias 指纹库。\n"+Results.Text;
        }
        finally {
            Status.Text=(source.IsCancellationRequested?"已停止 · ":"")+$"收到回答 {valid}/{jobs.Count}" + (behavior?" · Dubias 本地分析":$" · 返回指纹 {list.Count} 次，{list.Distinct().Count()} 种");
            Mode.IsEnabled=true;
            if(depth>0){
                var reports=new List<string>();
                foreach(var group in jobs.GroupBy(j=>j.account)){
                    var first=group.First();
                    var items=scores.Where(x=>x.account==group.Key).ToList();
                    var title=$"{selected[group.Key].Check.Content} · {first.uri.Host} · {model} · {Mode.Text} · {effort} · {rounds} 轮";
                    var detail=string.Join("  ",items.GroupBy(x=>x.quiz.Category).Select(g=>$"{g.Key} {g.Count(x=>x.pass)}/{g.Count()}"));
                    if(items.Count>0)detail+=$"\n有效回答 {items.Count}/{group.Count()} · 通过率 {items.Average(x=>x.pass?100:0):0.#}% · 平均 {items.Average(x=>x.seconds):0.00} 秒";
                    string grade="未完成 · 不计总分，未写入基线";
                    if(!source.IsCancellationRequested && !errors.Contains(group.Key)&&items.Count==group.Count()){
                        var score=items.Sum(x=>x.pass?x.quiz.Weight:0)/(double)(depth*rounds);
                        var id=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes($"{first.uri}|{first.key}|{model}|{depth}|{rounds}|{effort}|{Parallelism.Text}")));
                        grade=$"{score:0.#} / 100 分 · "+LabHistory.Save(id,title,score,detail);
                    }
                    reports.Add($"{title}\n{grade}\n{detail}");
                }
                Heading.Text="测智报告 · 分数仅反映本题库表现";
                Results.Text=string.Join("\n\n",reports)+"\n\n逐题明细\n"+Results.Text;
                _ = Dispatcher.BeginInvoke(new Action(()=>Heading.BringIntoView()));
            }
            Go.Content="开始测试";Inputs.IsEnabled=true;cancel=null;
        }
    }
}
