using Necromancer.Experimental;
internal static class ReliabilityTests
{
    internal static void Run()
    {
        int n=0; const long one=65536;
        void Check(bool value,string name){if(!value)throw new Exception(name);n++;Console.WriteLine("PASS "+name);}
        var retries=new RestoreAttempts();
        Check(retries.Ready("a",0),"new missing member can be restored");
        Check(retries.Fail("a",RestoreIssue.ResourceLoading,0),"first failure logs its reason");
        Check(!retries.Ready("a",10*one-1)&&retries.Ready("a",10*one),"resource retries respect the first ten-second boundary");
        Check(!retries.Fail("a",RestoreIssue.ResourceLoading,10*one)&&!retries.Ready("a",30*one-1)&&retries.Ready("a",30*one),"same failure is quiet and exponential retry increases to twenty seconds");
        long now=30*one;for(int i=0;i<12;i++){retries.Fail("a",RestoreIssue.BeforeSpawn,now);now+=120*one;}
        retries.Fail("a",RestoreIssue.BeforeSpawn,now);
        Check(!retries.Ready("a",now+120*one-1)&&retries.Ready("a",now+120*one),"retry delay caps at two minutes");
        Check(retries.Ready("other",0),"failed resource does not block other members");
        Check(retries.Fail("a",RestoreIssue.Uncertain,now)&&!retries.Ready("a",long.MaxValue),"uncertain native spawn never retries automatically");
        Check(retries.Blocked("a")&&retries.Status("a",now).Contains("记录保留"),"uncertain spawn is visibly retained for investigation");
        retries.Fail("b",RestoreIssue.Unsupported,0);
        Check(!retries.Ready("b",long.MaxValue)&&retries.Status("b",0).Contains("类型不支持"),"unsupported types remain blocked with a specific reason");
        retries.Remove("a");Check(retries.Ready("a",0),"confirmed success clears stale retry state");
        retries.Clear();Check(retries.Ready("b",0),"new world resets session retry decisions");
        var counts=RosterCounts.Count(new[]{(true,false,false,false),(true,true,false,true),(false,true,true,true),(false,false,false,false),(false,false,false,true)});
        Check(counts.Total==5&&counts.Present==1&&counts.Recovering==1&&counts.Stored==1&&counts.Waiting==1&&counts.Attention==1,"roster primary states are mutually exclusive even with overlapping flags");
        var plan=new Dictionary<string,bool>{{"a",false},{"b",true}};
        Check(DeploymentFeedback.Describe(plan,new[]{("a",false,false),("b",true,false)}).Contains("放出 0/1"),"desired state never falsely reports native deployment completion");
        Check(DeploymentFeedback.Describe(plan,new[]{("a",true,false),("b",false,false)}).Contains("阵容已到位"),"confirmed native presence and absence complete the operation");
        Check(DeploymentFeedback.Describe(plan,new[]{("a",false,true),("b",false,false)}).Contains("需核查"),"partial deployment surfaces retained blocked members");
        Check(!DeploymentFeedback.Describe(plan,new[]{("b",false,false)}).Contains("已到位"),"missing roster rows cannot count as successful operation");
        var directory = Path.Combine(Path.GetTempPath(), "necromancer-save-failure-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var errors = new List<string>();
            var store = new ArmySaveStore(directory, errors.Add);
            var document = new ArmyDocument { CharacterId = "failure-character", RealmId = "failure-realm" };
            store.Save(document); store.Flush();
            Check(!store.IsWriting && store.LastError == null, "completed durable save clears the writing indicator");
            var primary = Directory.GetFiles(directory, "*.json").Single();
            var before = File.ReadAllBytes(primary);
            using (var locked = new FileStream(primary + ".tmp", FileMode.Create, FileAccess.ReadWrite, FileShare.None))
            {
                store.Save(document); store.Flush();
                Check(!store.IsWriting && store.LastError != null && errors.Count == 1, "blocked disk write reports failure instead of claiming saved");
                Check(File.ReadAllBytes(primary).SequenceEqual(before), "failed disk write preserves the previous army file byte for byte");
            }
            store.Save(document); store.Flush();
            Check(!store.IsWriting && store.LastError == null && store.Load(document.CharacterId, document.RealmId).CharacterId == document.CharacterId,
                "a later confirmed disk write clears the error and reloads successfully");
        }
        finally { foreach (var file in Directory.GetFiles(directory)) File.Delete(file); Directory.Delete(directory); }
        Console.WriteLine($"{n} reliability checks passed. Native spawn and UI require gameplay acceptance.");
    }
}
