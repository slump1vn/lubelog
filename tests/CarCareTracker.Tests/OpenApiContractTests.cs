using CarCareTracker.Models;
using CarCareTracker.Models.Api;
using System.Text.Json;
using Xunit;

namespace CarCareTracker.Tests
{
    /// <summary>The published OpenAPI file must list every field the API v1 classes send.</summary>
    public class OpenApiContractTests
    {
        private static JsonElement Schemas()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "CarCareTracker.csproj")))
            {
                dir = dir.Parent;
            }
            Assert.NotNull(dir);
            var json = File.ReadAllText(Path.Combine(dir!.FullName, "wwwroot", "api", "openapi-v1.json"));
            return JsonDocument.Parse(json).RootElement.GetProperty("components").GetProperty("schemas");
        }

        private static JsonElement HaSchemas()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "CarCareTracker.csproj")))
            {
                dir = dir.Parent;
            }
            Assert.NotNull(dir);
            var json = File.ReadAllText(Path.Combine(dir!.FullName, "wwwroot", "api", "openapi-ha.json"));
            return JsonDocument.Parse(json).RootElement.GetProperty("components").GetProperty("schemas");
        }

        [Theory]
        [InlineData(typeof(HaSummaryDto), "HaSummary")]
        [InlineData(typeof(HaFinanceDto), "HaFinance")]
        [InlineData(typeof(UpcomingDto), "HaUpcoming")]
        [InlineData(typeof(HaLimitDto), "HaLimit")]
        [InlineData(typeof(HaVehiclesDto), "HaVehicles")]
        [InlineData(typeof(HaReminderDto), "HaReminder")]
        [InlineData(typeof(HaTasksDto), "HaTasks")]
        [InlineData(typeof(HaTaskDto), "HaTask")]
        [InlineData(typeof(HaTaskReminderDto), "HaTaskReminder")]
        [InlineData(typeof(TaskMemberDto), "TaskMember")]
        [InlineData(typeof(HaSpendRequestDto), "HaSpendRequest")]
        public void EveryHomeAssistantFieldIsDocumented(Type dto, string schemaName)
        {
            var documented = HaSchemas().GetProperty(schemaName).GetProperty("properties").EnumerateObject().Select(x => x.Name).ToHashSet();
            var sent = dto.GetProperties().Select(x => JsonNamingPolicy.CamelCase.ConvertName(x.Name)).ToHashSet();
            Assert.Equal(sent.OrderBy(x => x), documented.OrderBy(x => x));
        }

        [Theory]
        [InlineData(typeof(TaskDraftDto), "TaskDraft")]
        [InlineData(typeof(TaskNoteReadResult), "TaskNoteReadResult")]
        [InlineData(typeof(TaskBatchRequest), "TaskBatchRequest")]
        [InlineData(typeof(TaskBatchResult), "TaskBatchResult")]
        [InlineData(typeof(TaskBatchFailure), "TaskBatchFailure")]
        [InlineData(typeof(MeDto), "Me")]
        [InlineData(typeof(AccountDto), "Account")]
        [InlineData(typeof(CycleDto), "Cycle")]
        [InlineData(typeof(BalancePointDto), "BalancePoint")]
        [InlineData(typeof(UpcomingDto), "Upcoming")]
        [InlineData(typeof(TransactionDto), "Transaction")]
        [InlineData(typeof(DashboardDto), "Dashboard")]
        [InlineData(typeof(CategoryLimitDto), "CategoryLimit")]
        [InlineData(typeof(DebtStatusDto), "DebtStatus")]
        [InlineData(typeof(ForecastDto), "Forecast")]
        [InlineData(typeof(MoneyMeetingDto), "MoneyMeeting")]
        [InlineData(typeof(MoneyMeetingNoteDto), "MoneyMeetingNote")]
        [InlineData(typeof(MoneyMeetingNoteInputDto), "MoneyMeetingNoteInput")]
        [InlineData(typeof(SpendFundDto), "SpendFund")]
        [InlineData(typeof(SpendRequestDto), "SpendRequest")]
        [InlineData(typeof(SpendRequestListDto), "SpendRequestList")]
        [InlineData(typeof(SpendRequestInputDto), "SpendRequestInput")]
        [InlineData(typeof(SpendAnswerDto), "SpendAnswer")]
        [InlineData(typeof(TransactionPageDto), "TransactionPage")]
        [InlineData(typeof(BudgetDto), "Budget")]
        [InlineData(typeof(BudgetIncomeDto), "BudgetIncome")]
        [InlineData(typeof(BudgetAllocationDto), "BudgetAllocation")]
        [InlineData(typeof(BudgetFundDto), "BudgetFund")]
        [InlineData(typeof(BudgetCategoryDto), "BudgetCategory")]
        [InlineData(typeof(BudgetDebtDto), "BudgetDebt")]
        [InlineData(typeof(BalanceGapDto), "BalanceGap")]
        [InlineData(typeof(ReconciliationDto), "Reconciliation")]
        [InlineData(typeof(ManualTransactionRequest), "ManualTransactionRequest")]
        [InlineData(typeof(SyncResultDto), "SyncResult")]
        [InlineData(typeof(SessionDto), "Session")]
        [InlineData(typeof(ReceiptReadingDto), "ReceiptReading")]
        [InlineData(typeof(ApiIssueDto), "ApiIssue")]
        [InlineData(typeof(FoodLabelReading), "FoodLabelReading")]
        [InlineData(typeof(NutrientRating), "NutrientRating")]
        [InlineData(typeof(FoodNote), "FoodNote")]
        [InlineData(typeof(AdditiveFinding), "AdditiveFinding")]
        [InlineData(typeof(AllergenFinding), "AllergenFinding")]
        [InlineData(typeof(FoodLabelAnalysis), "FoodLabelAnalysis")]
        [InlineData(typeof(FoodScan), "FoodScan")]
        [InlineData(typeof(FoodReadResult), "FoodReadResult")]
        [InlineData(typeof(FoodAnalyzeRequest), "FoodAnalyzeRequest")]
        [InlineData(typeof(FoodMember), "FoodMember")]
        [InlineData(typeof(FoodMemberSet), "FoodMemberSet")]
        [InlineData(typeof(FoodMembersInput), "FoodMembersInput")]
        [InlineData(typeof(FoodLimitShare), "FoodLimitShare")]
        [InlineData(typeof(FoodMemberAdvice), "FoodMemberAdvice")]
        [InlineData(typeof(HealthMeasurement), "HealthMeasurement")]
        [InlineData(typeof(HealthMeasurementInput), "HealthMeasurementInput")]
        [InlineData(typeof(HealthPoint), "HealthPoint")]
        [InlineData(typeof(HealthMemberSummary), "HealthMemberSummary")]
        [InlineData(typeof(HealthOverview), "HealthOverview")]
        [InlineData(typeof(FoodAnalyzeResult), "FoodAnalyzeResult")]
        [InlineData(typeof(AssistantSuggestionsDto), "AssistantSuggestions")]
        [InlineData(typeof(AssistantFact), "AssistantFact")]
        [InlineData(typeof(AssistantMessage), "AssistantMessage")]
        [InlineData(typeof(AssistantHistoryPage), "AssistantHistoryPage")]
        [InlineData(typeof(AssistantChatRequest), "AssistantChatRequest")]
        [InlineData(typeof(AssistantReply), "AssistantReply")]
        [InlineData(typeof(AiDraft), "AiDraft")]
        [InlineData(typeof(AiPayment), "AiPayment")]
        [InlineData(typeof(AiPaymentMatch), "AiPaymentMatch")]
        [InlineData(typeof(AiAttachPaymentRequest), "AiAttachPaymentRequest")]
        [InlineData(typeof(UploadedFiles), "UploadedFile")]
        [InlineData(typeof(TaskMemberDto), "TaskMember")]
        [InlineData(typeof(TaskReminderDto), "TaskReminder")]
        [InlineData(typeof(TaskDto), "Task")]
        [InlineData(typeof(TaskDoneDto), "TaskDone")]
        [InlineData(typeof(TaskListDto), "TaskList")]
        [InlineData(typeof(TaskInput), "TaskInput")]
        [InlineData(typeof(TaskOccurrenceRequest), "TaskOccurrenceRequest")]
        [InlineData(typeof(TaskSettingsDto), "TaskSettings")]
        public void EveryFieldIsDocumented(Type dto, string schemaName)
        {
            var documented = Schemas().GetProperty(schemaName).GetProperty("properties").EnumerateObject().Select(x => x.Name).ToHashSet();
            var sent = dto.GetProperties().Select(x => JsonNamingPolicy.CamelCase.ConvertName(x.Name)).ToHashSet();
            Assert.Equal(sent.OrderBy(x => x), documented.OrderBy(x => x));
        }
    }
}
