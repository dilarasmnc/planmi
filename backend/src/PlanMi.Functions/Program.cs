using Microsoft.Azure.Functions.Worker.Builder;
using Microsoft.Extensions.Hosting;
using PlanMi.Application;
using PlanMi.Infrastructure;
using PlanMi.Jobs;

// Yalnızca zamanlayıcı tetikleyicileri: iş mantığı PlanMi.Jobs'ta (başka bir barındırmaya taşınırken yalnızca bu proje değişir).
// Ayarlar API ile aynı ortam değişkenleridir (ConnectionStrings__Default, Email__*, App__PublicWebUrl).
var builder = FunctionsApplication.CreateBuilder(args);
builder.Services.AddApplication(builder.Configuration);
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddJobs();
builder.Build().Run();
