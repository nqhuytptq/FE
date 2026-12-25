using DebtManagement.Application.Interfaces;
using DebtManagement.Domain.Entities;
using DebtManagement.Shared.DTOs;

// Repository giả lưu trong bộ nhớ; các hàm mà test không dùng tới trả về null.
internal class FakeSettings:ISystemSettingService{
    public bool Multiple = true;
    public Task<bool> IsMultipleDebtItemsAllowedAsync()=>Task.FromResult(Multiple);
    public Task<DebtItemModeSettingInfo> GetDebtItemModeSettingAsync()=>null;
    public Task SetMultipleDebtItemsAllowedAsync(bool a,Guid b)=>null;
    public Task<bool> IsDebtItemRequiredOnCreateAsync()=>Task.FromResult(false);
    public Task<RequireDebtItemSettingInfo> GetRequireDebtItemSettingAsync()=>null;
    public Task SetRequireDebtItemOnCreateAsync(bool a,Guid b)=>null;
    // Ngày bật chuyển PKT; null = đang tắt
    public DateTime? PktSince = new(2026,10,1,0,0,0,DateTimeKind.Utc);
    public Task<bool> IsPktTransferEnabledAsync()=>Task.FromResult(PktSince!=null);
    public Task<PktTransferSettingInfo> GetPktTransferSettingAsync()=>Task.FromResult(new PktTransferSettingInfo(PktSince!=null,PktSince,PktSince,null));
    public Task SetPktTransferEnabledAsync(bool a,Guid b){PktSince=a?DateTime.UtcNow:null;return Task.CompletedTask;}}
internal class FakeSettingRepo:ISystemSettingRepository{
    public Dictionary<string,SystemSetting> L=new();
    public Task<SystemSetting> GetByKeyAsync(string k)=>Task.FromResult(L.GetValueOrDefault(k));
    public Task UpsertAsync(SystemSetting s){L[s.Key]=s;return Task.CompletedTask;}}
internal class FakeDepts:IDepartmentRepository{
    public List<Department> L=new();
    public Department Add(string c){var d=new Department{Code=c,Name=c};L.Add(d);return d;}
public Task<List<Department>> GetAllAsync()=>Task.FromResult(L);
    public Task<Department> GetByIdAsync(Guid i)=>Task.FromResult(L.Find(x=>x.Id==i));
    public Task<Department> GetByCodeAsync(string c)=>Task.FromResult(L.Find(x=>x.Code==c));
public Task<List<DepartmentDto>> GetAllWithStatsAsync(string k)=>null;
    public Task<bool> ExistsByCodeAsync(string c,Guid? e)=>null;
    public Task<bool> ExistsByNameAsync(string c,Guid? e)=>null;
    public Task<string> GetDeleteBlockerReasonAsync(Guid i)=>null;
    public Task<Department> AddAsync(Department d)=>null;
    public Task UpdateAsync(Department d)=>null;
    public Task DeleteAsync(Department d)=>null;}
internal class FakeUsers(FakeDepts D):IUserRepository{
    public List<AppUser> L=new();
    public AppUser Add(string n,string r,Department d){var u=new AppUser{Name=n,Email=n,Role=r,Department=d,DepartmentId=d?.Id};L.Add(u);return u;}
Task<IReadOnlyList<AppUser>> A()=>Task.FromResult<IReadOnlyList<AppUser>>(L);
    public Task<IReadOnlyList<AppUser>> GetAllAsync()=>A();
    public Task<IReadOnlyList<AppUser>> GetActiveAsync()=>A();
    public Task<IReadOnlyList<AppUser>> GetByDepartmentAsync(Guid d)=>A();
public Task<AppUser> GetByIdAsync(Guid i)=>Task.FromResult(L.Find(x=>x.Id==i));
    public Task<AppUser> GetFreshByIdAsync(Guid i)=>GetByIdAsync(i);
    public Task<AppUser> GetForUpdateAsync(Guid i)=>GetByIdAsync(i);
    public Task<AppUser> GetByEmailAsync(string e)=>Task.FromResult(L.Find(x=>x.Email==e));
    public Task AddAsync(AppUser u){u.Department=D.L.Find(x=>x.Id==u.DepartmentId);L.Add(u);return Task.CompletedTask;}
    public Task UpdateAsync(AppUser u){u.Department=D.L.Find(x=>x.Id==u.DepartmentId);return Task.CompletedTask;}}
internal class FakeDocs(FakeDepts D, FakeUsers U):IDebtDocumentRepository{
    public Dictionary<Guid,DebtDocument> L=new();
DebtDocument F(DebtDocument d){if(d==null)return null;d.CurrentDepartment=D.L.Find(x=>x.Id==d.CurrentDepartmentId);d.CreatedByUser=U.L.Find(x=>x.Id==d.CreatedByUserId);foreach(var i in d.DebtItems){i.SourceDepartment=D.L.Find(x=>x.Id==i.SourceDepartmentId);i.TargetDepartment=D.L.Find(x=>x.Id==i.TargetDepartmentId);}return d;}
public Task<DebtDocument> GetByIdAsync(Guid i)=>Task.FromResult(F(L.GetValueOrDefault(i)));
    public Task<DebtDocument> GetDetailByIdAsync(Guid i)=>GetByIdAsync(i);
    public Task<DebtDocument> GetDetailForReadAsync(Guid i)=>GetByIdAsync(i);
    public Task LockForUpdateAsync(Guid i)=>Task.CompletedTask;
public Task<bool> TryTakePqlnOwnershipAsync(Guid i,Guid s,DateTime t){var d=L[i];d.PqlnReceiverId=s;d.Status=DocumentStatus.PqlnReceived;return Task.FromResult(true);}
public Task<bool> TryTakePdvOwnershipAsync(Guid i,Guid s,DateTime t){var d=L[i];d.PdvReceiverId=s;d.Status=DocumentStatus.PdvReceived;return Task.FromResult(true);}
public Task<IReadOnlyList<DebtDocument>> GetAllAsync(string s,Guid? d,string q)=>Task.FromResult<IReadOnlyList<DebtDocument>>(L.Values.Select(F).Where(x=>q==null||x.DocumentNumber.Contains(q)).ToList());
public Task<IReadOnlyList<CirculationHistory>> GetHistoryAsync(Guid i)=>Task.FromResult<IReadOnlyList<CirculationHistory>>(L[i].History.ToList());
    public Task<IReadOnlyList<DocumentEditLog>> GetEditLogsAsync(Guid i)=>Task.FromResult<IReadOnlyList<DocumentEditLog>>(L[i].EditLogs.ToList());
public Task<IReadOnlyList<DebtItem>> GetDebtItemsAsync(Guid i)=>Task.FromResult<IReadOnlyList<DebtItem>>(F(L[i]).DebtItems.ToList());
public Task AddAsync(DebtDocument d){
        L[d.Id]=d;return Task.CompletedTask;}public Task UpdateAsync(DebtDocument d)=>Task.CompletedTask;
    public Task DeleteAsync(Guid i){L.Remove(i);return Task.CompletedTask;}
public Task AddCirculationEntryAsync(CirculationHistory e){
        L[e.DebtDocumentId].History.Add(e);return Task.CompletedTask;}public Task AddEditLogAsync(DocumentEditLog e){
        L[e.DebtDocumentId].EditLogs.Add(e);return Task.CompletedTask;}
public Task AddDebtItemsAsync(IEnumerable<DebtItem> x){foreach(var i in x)L[i.DebtDocumentId].DebtItems.Add(i);return Task.CompletedTask;}public Task RemoveDebtItemsAsync(Guid i)=>Task.CompletedTask;
    public Task UpdateDebtItemAsync(DebtItem i)=>Task.CompletedTask;
public Task DeleteDebtItemAsync(Guid i){foreach(var d in L.Values){var x=d.DebtItems.FirstOrDefault(y=>y.Id==i);if(x!=null)d.DebtItems.Remove(x);}return Task.CompletedTask;}
public Task ExecuteInTransactionAsync(Func<Task> a)=>a();
    public Task<T> ExecuteInTransactionAsync<T>(Func<Task<T>> a)=>a();}
internal class FakeKpi:IKpiRepository{
    public List<DebtDocument> L;public KpiConfig c=new();
    public Task<List<WorkCalendarHoliday>> GetHolidaysAsync(int? y)=>Task.FromResult(new List<WorkCalendarHoliday>());
    public Task<WorkCalendarHoliday> GetHolidayByDateAsync(DateOnly d)=>null;
    public Task AddHolidayAsync(WorkCalendarHoliday h)=>null;
    public Task DeleteHolidayAsync(Guid i)=>null;
public Task<KpiConfig> GetOrCreateConfigAsync()=>Task.FromResult(c);
    public Task SaveConfigAsync(KpiConfig x)=>null;
    public Task<List<DebtDocument>> GetDocumentsForKpiAsync(DateOnly e)=>Task.FromResult(L);
    public Task<List<DebtDocument>> GetDocumentsByIdsAsync(IReadOnlyCollection<Guid> i)=>Task.FromResult(L);
public Task<KpiPeriod> GetPeriodAsync(int y,int m)=>Task.FromResult<KpiPeriod>(null);
    public Task<List<KpiPeriod>> GetPeriodsInRangeAsync(int a,int b,int c,int d)=>null;
    public Task SaveNewPeriodAsync(KpiPeriod p)=>Task.CompletedTask;
    public Task ReplacePeriodViolationsAsync(KpiPeriod p,List<KpiViolationItem> n)=>null;
    public Task<KpiViolationItem> GetViolationItemAsync(Guid i)=>null;
    public Task UpdateViolationItemAsync(KpiViolationItem i)=>null;
    public Task UpdatePeriodAsync(KpiPeriod p)=>null;}
internal class FakeProgress:IProgressRecordRepository{
    public List<ProgressRecord> L=new();
    public Task<IReadOnlyList<ProgressRecord>> GetAllAsync()=>Task.FromResult<IReadOnlyList<ProgressRecord>>(L.ToList());
    public Task<IReadOnlyList<ProgressRecord>> GetByDocumentAsync(Guid i)=>Task.FromResult<IReadOnlyList<ProgressRecord>>(L.Where(x=>x.SourceDocumentId==i).ToList());
    public Task<int> CountActiveDueByAsync(DateOnly d)=>Task.FromResult(L.Count(x=>x.Status=="active"&&x.DueDate<=d));
    public Task<ProgressRecord> GetForUpdateAsync(Guid i)=>Task.FromResult(L.Find(x=>x.Id==i));
    public Task<IReadOnlyList<ProgressRecordLog>> GetLogsAsync(Guid i)=>Task.FromResult<IReadOnlyList<ProgressRecordLog>>(L.Find(x=>x.Id==i).Logs.ToList());
    public Task<string> FindCustomerNameAsync(string c)=>Task.FromResult(L.Find(x=>x.CustomerCif==c)?.CustomerName);
    public Task AddAsync(IEnumerable<ProgressRecord> r){L.AddRange(r);return Task.CompletedTask;}
    public Task SaveAsync(ProgressRecord r,ProgressRecordLog l){r.Logs.Add(l);return Task.CompletedTask;}}
