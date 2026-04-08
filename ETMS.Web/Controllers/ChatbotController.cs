using Azure;
using Azure.AI.OpenAI;
using ETMS.Application.DTOs.Chatbot;
using ETMS.Application.DTOs.Dashboard;
using ETMS.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;
using System.Text;

namespace ETMS.Web.Controllers
{
    [Authorize]
    public class ChatbotController : Controller
    {
        private readonly IConfiguration _config;
        private readonly ITransferRequestRepository _transferRepo;
        private readonly IApprovalDashboardRepository _approvalRepo;
        private readonly IEmployeeRepository _empRepo;
        private readonly ReportGeneratorService _reportService;

        public ChatbotController(
            IConfiguration config,
            ITransferRequestRepository transferRepo,
            IApprovalDashboardRepository approvalRepo,
            IEmployeeRepository empRepo,
            ReportGeneratorService reportService)
        {
            _config = config;
            _transferRepo = transferRepo;
            _approvalRepo = approvalRepo;
            _empRepo = empRepo;
            _reportService = reportService;
        }

        private string GetRole() =>
            User.FindFirst(ClaimTypes.Role)?.Value ?? "Employee";

        private int GetEmployeeId() =>
            int.Parse(
                User.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? "0");

        // ── Main endpoint ────────────────────────────────────
        [HttpPost]
        public async Task<IActionResult> Ask(
            [FromBody] ChatMessageDto request)
        {
            try
            {
                var role = GetRole();
                var employeeId = GetEmployeeId();
                var isAgent = role is "HR" or "HOD" or "Manager";

                var contextData = await BuildContextData(role, employeeId);
                var reply = await CallAzureAI(
                                      role, contextData, request.Message);

                string? pdfUrl = null;
                string? excelUrl = null;
                string? reportName = null;

                if (isAgent && IsReportRequest(request.Message))
                {
                    var rd = await BuildReportData(role, employeeId);
                    reportName = rd.Title;
                    pdfUrl = _reportService.GeneratePdf(
                                     rd.Title, rd.Headers,
                                     rd.Rows, rd.Summary);
                    excelUrl = _reportService.GenerateExcel(
                                     rd.Title, rd.Headers,
                                     rd.Rows, rd.Summary);
                }

                return Json(new AgentResponseDto
                {
                    Reply = reply,
                    Role = role,
                    Success = true,
                    HasPdf = pdfUrl != null,
                    HasExcel = excelUrl != null,
                    PdfUrl = pdfUrl,
                    ExcelUrl = excelUrl,
                    ReportName = reportName
                });
            }
            catch (Exception ex)
            {
                return Json(new AgentResponseDto
                {
                    Reply = $"Error: {ex.Message} | Inner: {ex.InnerException?.Message}",
                    Success = true,
                    Error = ex.Message
                });
            }
        }

        // ── Detect report request ─────────────────────────────
        private bool IsReportRequest(string msg)
        {
            msg = msg.ToLower();
            return msg.Contains("report") || msg.Contains("export")
                || msg.Contains("download") || msg.Contains("generate")
                || msg.Contains("pdf") || msg.Contains("excel")
                || msg.Contains("summary") || msg.Contains("delayed")
                || msg.Contains("all transfer");
        }

        // ── Call Azure AI Foundry ─────────────────────────────
        private async Task<string> CallAzureAI(
            string role, string contextData, string userMessage)
        {
            var endpoint = _config["AzureOpenAI:Endpoint"]!;
            var apiKey = _config["AzureOpenAI:ApiKey"]!;
            var deployment = _config["AzureOpenAI:DeploymentName"]!;

            var client = new OpenAIClient(
                new Uri(endpoint),
                new AzureKeyCredential(apiKey));

            var systemPrompt = BuildSystemPrompt(role, contextData);

            var options = new ChatCompletionsOptions
            {
                DeploymentName = deployment,
                Messages =
                {
                    new ChatRequestSystemMessage(systemPrompt),
                    new ChatRequestUserMessage(userMessage)
                },
                MaxTokens = 500,
                Temperature = 0.7f
            };

            var response = await client.GetChatCompletionsAsync(options);
            return response.Value.Choices[0].Message.Content;
        }

        // ── Build DB context data ─────────────────────────────
        private async Task<string> BuildContextData(
            string role, int employeeId)
        {
            var sb = new StringBuilder();
            try
            {
                if (role == "HR")
                {
                    var metrics = await _approvalRepo.GetHRMetricsAsync();
                    var pending = await _approvalRepo.GetPendingForHRAsync();
                    var all = await _approvalRepo.GetAllRequestsAsync(
                                      null, null, null);

                    var delayed = all.Where(r =>
                        r.FinalStatus == "Pending" &&
                        (DateTime.Now - r.ActionedOn).TotalDays > 7)
                        .ToList();

                    sb.AppendLine("HR REAL DATA:");
                    sb.AppendLine(
                        $"ActiveRequests:{metrics.ActiveRequests} " +
                        $"PendingApprovals:{metrics.PendingApprovals} " +
                        $"Rejected:{metrics.Rejected} " +
                        $"Delayed:{delayed.Count} " +
                        $"OpenPositions:{metrics.TotalOpenPositions}");

                    if (pending.Any())
                    {
                        sb.AppendLine("PENDING HR APPROVAL:");
                        foreach (var p in pending.Take(5))
                            sb.AppendLine(
                                $"- {p.EmployeeName}: " +
                                $"{p.FromLocation} to {p.TargetLocation}");
                    }

                    if (delayed.Any())
                    {
                        sb.AppendLine("DELAYED:");
                        foreach (var d in delayed.Take(5))
                            sb.AppendLine(
                                $"- {d.EmployeeName}: " +
                                $"{d.TargetLocation} " +
                                $"Status:{d.FinalStatus}");
                    }
                }
                else if (role == "HOD")
                {
                    var metrics = await _approvalRepo
                                        .GetHODMetricsAsync(employeeId);
                    var pending = await _approvalRepo
                                        .GetPendingForHODAsync(employeeId);
                    var positions = await _approvalRepo
                                        .GetAllOpenPositionsAsync();

                    sb.AppendLine("HOD REAL DATA:");
                    sb.AppendLine(
                        $"PendingApprovals:{metrics.PendingApprovals} " +
                        $"ActiveRequests:{metrics.ActiveRequests} " +
                        $"OpenPositions:{positions.Count()}");

                    if (pending.Any())
                    {
                        sb.AppendLine("PENDING HOD APPROVAL:");
                        foreach (var p in pending)
                            sb.AppendLine(
                                $"- {p.EmployeeName}: " +
                                $"{p.FromLocation} to {p.TargetLocation}");
                    }
                }
                else if (role == "Manager")
                {
                    var metrics = await _approvalRepo
                                      .GetManagerMetricsAsync(employeeId);
                    var pending = await _approvalRepo
                                      .GetPendingForManagerAsync(employeeId);

                    sb.AppendLine("MANAGER REAL DATA:");
                    sb.AppendLine(
                        $"PendingApprovals:{metrics.PendingApprovals} " +
                        $"ActiveRequests:{metrics.ActiveRequests} " +
                        $"Rejected:{metrics.Rejected}");

                    if (pending.Any())
                    {
                        sb.AppendLine("PENDING MANAGER APPROVAL:");
                        foreach (var p in pending)
                            sb.AppendLine(
                                $"- {p.EmployeeName}: " +
                                $"{p.FromLocation} to {p.TargetLocation} " +
                                $"({p.RequestDate:dd MMM})");
                    }
                }
                else
                {
                    // Employee — own data only
                    var myReqs = (await _transferRepo
                                     .GetByEmployeeIdAsync(employeeId))
                                 .ToList();

                    sb.AppendLine("EMPLOYEE DATA:");
                    sb.AppendLine(
                        $"Total:{myReqs.Count} " +
                        $"Approved:{myReqs.Count(r => r.Status == "Approved")} " +
                        $"Pending:{myReqs.Count(r => r.Status == "Pending")} " +
                        $"Rejected:{myReqs.Count(r => r.Status == "Rejected")}");

                    var latest = myReqs
                        .OrderByDescending(r => r.RequestDate)
                        .FirstOrDefault();

                    if (latest != null)
                        sb.AppendLine(
                            $"LatestRequest: {latest.ToLocation} " +
                            $"Status:{latest.Status}");
                }
            }
            catch
            {
                sb.AppendLine("DB data unavailable. Use general ETMS knowledge.");
            }

            return sb.ToString();
        }

        // ── Build report data for PDF/Excel ──────────────────
        private async Task<ReportData> BuildReportData(
            string role, int employeeId)
        {
            if (role == "HR")
            {
                var all = await _approvalRepo
                                  .GetAllRequestsAsync(null, null, null);
                var metrics = await _approvalRepo.GetHRMetricsAsync();

                return new ReportData
                {
                    Title = "HR Transfer Report",
                    Summary = new Dictionary<string, string>
                    {
                        { "Active Requests",   metrics.ActiveRequests.ToString()   },
                        { "Pending Approvals", metrics.PendingApprovals.ToString() },
                        { "Rejected",          metrics.Rejected.ToString()         },
                        { "Open Positions",    metrics.TotalOpenPositions.ToString()}
                    },
                    Headers = new List<string>
                    {
                        "Employee", "To Location", "Department",
                        "Decision", "Status", "Actioned On"
                    },
                    Rows = all.Select(r => new List<string>
                    {
                        r.EmployeeName     ?? "",
                        r.TargetLocation   ?? "",
                        r.TargetDepartment ?? "",
                        r.Decision         ?? "",
                        r.FinalStatus      ?? "",
                        r.ActionedOn.ToString("dd MMM yyyy")
                    }).ToList()
                };
            }
            else if (role == "HOD")
            {
                var pending = await _approvalRepo
                                  .GetPendingForHODAsync(employeeId);
                var metrics = await _approvalRepo
                                  .GetHODMetricsAsync(employeeId);

                return new ReportData
                {
                    Title = "HOD Department Transfer Report",
                    Summary = new Dictionary<string, string>
                    {
                        { "Pending Approvals", metrics.PendingApprovals.ToString() },
                        { "Active Requests",   metrics.ActiveRequests.ToString()   }
                    },
                    Headers = new List<string>
                    {
                        "Employee", "Code", "From",
                        "To", "Date", "Status"
                    },
                    Rows = pending.Select(r => new List<string>
                    {
                        r.EmployeeName   ?? "",
                        r.EmployeeCode   ?? "",
                        r.FromLocation   ?? "",
                        r.TargetLocation ?? "",
                        r.RequestDate.ToString("dd MMM yyyy"),
                        r.CurrentStatus  ?? ""
                    }).ToList()
                };
            }
            else
            {
                // Manager
                var pending = await _approvalRepo
                                  .GetPendingForManagerAsync(employeeId);
                var metrics = await _approvalRepo
                                  .GetManagerMetricsAsync(employeeId);

                return new ReportData
                {
                    Title = "Manager Team Transfer Report",
                    Summary = new Dictionary<string, string>
                    {
                        { "Pending Approvals", metrics.PendingApprovals.ToString() },
                        { "Active Requests",   metrics.ActiveRequests.ToString()   }
                    },
                    Headers = new List<string>
                    {
                        "Employee", "Code", "From",
                        "To", "Date", "Status"
                    },
                    Rows = pending.Select(r => new List<string>
                    {
                        r.EmployeeName   ?? "",
                        r.EmployeeCode   ?? "",
                        r.FromLocation   ?? "",
                        r.TargetLocation ?? "",
                        r.RequestDate.ToString("dd MMM yyyy"),
                        r.CurrentStatus  ?? ""
                    }).ToList()
                };
            }
        }

        // ── System prompts ────────────────────────────────────
        private string BuildSystemPrompt(string role, string contextData)
        {
            var rolePrompt = role switch
            {
                "HR" =>
                    "You are ETMS HR Agent with FULL access to all transfer data. " +
                    "Help HR track transfers, delays, pending approvals and reporting status. " +
                    "When user asks for report/export, confirm you are generating PDF and Excel.",

                "HOD" =>
                    "You are ETMS HOD Agent for Head of Department. " +
                    "Help HOD review department transfers and approve requests. " +
                    "When user asks for report/export, confirm generating files.",

                "Manager" =>
                    "You are ETMS Manager Agent. " +
                    "Help manager review team transfers and pending approvals. " +
                    "When user asks for report/export, confirm generating files.",

                _ =>
                    "You are ETMS Employee Assistant. " +
                    "Help employee with their OWN transfer requests only. " +
                    "NEVER show other employees data."
            };

            return $@"{rolePrompt}

{contextData}

ETMS Transfer Approval Flow:
Employee → Manager → HOD → HR (Final approval)

Rules:
- Answer only from REAL DATA above
- Be concise and professional
- No unrelated topics
- Delayed = pending more than 7 days";
        }
    }

    // ── Report data helper class ──────────────────────────────
    public class ReportData
    {
        public string Title { get; set; } = "";
        public Dictionary<string, string> Summary { get; set; } = new();
        public List<string> Headers { get; set; } = new();
        public List<List<string>> Rows { get; set; } = new();
    }
}