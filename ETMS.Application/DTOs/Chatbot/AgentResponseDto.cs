namespace ETMS.Application.DTOs.Chatbot
{
    public class AgentResponseDto
    {
        public string Reply { get; set; } = string.Empty;
        public string Role { get; set; } = string.Empty;
        public bool Success { get; set; } = true;
        public bool HasPdf { get; set; } = false;
        public bool HasExcel { get; set; } = false;
        public string? PdfUrl { get; set; }
        public string? ExcelUrl { get; set; }
        public string? ReportName { get; set; }
        public string? Error { get; set; }
    }
}