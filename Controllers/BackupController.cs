using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PrintTrack.Services;

namespace PrintTrack.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class BackupController : ControllerBase
    {
        private readonly IDatabaseBackupService _backupService;
        private readonly ILogger<BackupController> _logger;

        public BackupController(IDatabaseBackupService backupService, ILogger<BackupController> logger)
        {
            _backupService = backupService;
            _logger = logger;
        }
        [HttpPost("trigger")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> TriggerBackup()
        {

            _logger.LogInformation("Database backup triggered");
            var result = await _backupService.BackupDatabaseAsync();

            return Ok(result);
        }
    }
}
