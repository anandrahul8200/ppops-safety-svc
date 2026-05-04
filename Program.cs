using System;
using System.Net.Http;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddControllers();
builder.Services.AddSingleton<SensorClient>();
builder.Services.AddSingleton<NotificationClient>();
builder.Services.AddSingleton<AuditClient>();
var app = builder.Build();
app.MapControllers();
app.MapGet("/health", () => "healthy");
app.Run();

namespace SafetySvc
{
    public class SensorClient
    {
        private readonly HttpClient _http = new();
        private readonly string _baseUrl = Environment.GetEnvironmentVariable("SENSOR_SVC_URL") ?? "http://localhost:8082";
        public async Task<string> GetReadingAsync(int equipmentId) => await _http.GetStringAsync($"{_baseUrl}/api/sensor/{equipmentId}");
        public async Task<string> GetBulkAsync(string ids) => await _http.GetStringAsync($"{_baseUrl}/api/sensor/bulk?ids={ids}");
    }

    public class NotificationClient
    {
        private readonly HttpClient _http = new();
        private readonly string _baseUrl = Environment.GetEnvironmentVariable("NOTIFICATION_SVC_URL") ?? "http://localhost:8083";
        public async Task<HttpResponseMessage> SendAlertAsync(string recipient, string subject, string body) =>
            await _http.PostAsJsonAsync($"{_baseUrl}/api/notification/alert", new { Recipient = recipient, Subject = subject, Body = body, AlertType = "safety" });
        public async Task<HttpResponseMessage> SendBulkAsync(string[] recipients, string subject, string body) =>
            await _http.PostAsJsonAsync($"{_baseUrl}/api/notification/bulk", new { Recipients = recipients, Subject = subject, Body = body, AlertType = "safety_critical" });
    }

    public class AuditClient
    {
        private readonly HttpClient _http = new();
        private readonly string _baseUrl = Environment.GetEnvironmentVariable("AUDIT_SVC_URL") ?? "http://localhost:8090";
        public async Task<HttpResponseMessage> LogEventAsync(string eventType, string details) =>
            await _http.PostAsJsonAsync($"{_baseUrl}/api/audit/log", new { EventType = eventType, Details = details, Timestamp = DateTime.UtcNow });
    }
}

namespace SafetySvc.Controllers
{
    [ApiController]
    [Route("api/safety")]
    public class SafetyController : ControllerBase
    {
        private readonly SensorClient _sensor;
        private readonly NotificationClient _notification;
        private readonly AuditClient _audit;

        public SafetyController(SensorClient sensor, NotificationClient notification, AuditClient audit)
        { _sensor = sensor; _notification = notification; _audit = audit; }

        [HttpGet("check/{equipmentId}")]
        public async Task<IActionResult> SafetyCheck(int equipmentId)
        {
            var reading = await _sensor.GetReadingAsync(equipmentId);
            await _audit.LogEventAsync("safety_check", $"Equipment {equipmentId} checked");
            return Ok(new { EquipmentId = equipmentId, SensorData = reading, SafetyStatus = "OK", CheckedAt = DateTime.UtcNow });
        }

        [HttpPost("emergency-alert")]
        public async Task<IActionResult> EmergencyAlert([FromBody] EmergencyRequest request)
        {
            var recipients = new[] { "safety-team@powergrid.local", "ops-manager@powergrid.local" };
            await _notification.SendBulkAsync(recipients, $"EMERGENCY: {request.AlertType}", request.Description);
            await _audit.LogEventAsync("emergency_alert", $"{request.AlertType}: {request.Description}");
            return Ok(new { Status = "emergency_notified", Recipients = recipients.Length });
        }
    }
    public class EmergencyRequest { public string AlertType { get; set; } public string Description { get; set; } public int EquipmentId { get; set; } }
}
