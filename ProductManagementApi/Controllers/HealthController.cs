// Provides the [AllowAnonymous] attribute.
// It allows these health-check endpoints to be called without authentication.
using Microsoft.AspNetCore.Authorization;

// Provides ControllerBase, IActionResult, ApiController,
// Route, HttpGet, and other ASP.NET Core MVC components.
using Microsoft.AspNetCore.Mvc;

// Provides the Entity Framework Core database context used by the application.
using ProductManagementApi.Data;

namespace ProductManagementApi.Controllers
{
    // Defines the common URL prefix for every action in this controller.
    // All endpoints in this controller begin with /api/health.
    [Route("api/health")]

    // Enables automatic API-controller behavior such as model validation
    // and attribute-based routing.
    [ApiController]

    // Allows Kubernetes and other monitoring tools to call these endpoints
    // without providing an authentication token.
    [AllowAnonymous]
    public class HealthController : ControllerBase
    {
        // Used to check whether the application can connect to Azure SQL Database.
        private readonly ApplicationDbContext _dbContext;

        // Used to write health-check results to the configured logging providers,
        // such as Serilog Console and File sinks.
        private readonly ILogger<HealthController> _logger;

        // Provides application lifecycle events such as:
        // ApplicationStarted, ApplicationStopping, and ApplicationStopped.
        private readonly IHostApplicationLifetime _applicationLifetime;

        // ASP.NET Core dependency injection supplies the required services
        // when it creates the HealthController.
        public HealthController(
            ApplicationDbContext dbContext,
            ILogger<HealthController> logger,
            IHostApplicationLifetime applicationLifetime)
        {
            // Stores the injected database context for readiness checks.
            _dbContext = dbContext;

            // Stores the injected logger for writing health-check messages.
            _logger = logger;

            // Stores the application-lifetime service for startup verification.
            _applicationLifetime = applicationLifetime;
        }


        //[HttpGet("Status")]
        //public IActionResult GetHealthStatus()
        //{
        //    return Ok(new
        //    {
        //        Application = "Product Management API Docker",
        //        Status = "Running from the Docker image built by GitHub Actions"
        //    });
        //}

        // ------------------------------------------------------------
        // General Health Information Endpoint
        // ------------------------------------------------------------

        // Handles:
        // GET /api/health
        //
        // This endpoint does not perform a Kubernetes probe check.
        // It simply displays information about the available endpoints.
        [HttpGet]
        public IActionResult GetHealthCheckInformation()
        {
            // Returns HTTP 200 OK with an anonymous JSON object.
            return Ok(new
            {
                // Identifies the application.
                Application = "Product Management API",

                // Indicates that the API process is responding.
                Status = "Running",

                // Guides users toward the dedicated probe endpoints.
                Message = "Use the individual endpoints for Kubernetes health probes.",

                // Lists the endpoints configured for Kubernetes probes.
                Endpoints = new
                {
                    // Used by the Kubernetes startup probe.
                    Startup = "/api/health/startup",

                    // Used by the Kubernetes liveness probe.
                    Liveness = "/api/health/live",

                    // Used by the Kubernetes readiness probe.
                    Readiness = "/api/health/ready"
                },

                // Records the time at which the response was generated.
                CheckedAtUtc = DateTimeOffset.UtcNow
            });
        }

        // ------------------------------------------------------------
        // Startup Probe Endpoint
        // ------------------------------------------------------------

        // Handles:
        // GET /api/health/startup
        //
        // Kubernetes uses this endpoint to determine whether the application
        // has completed its startup process.
        //
        // Until the startup probe succeeds, Kubernetes does not execute
        // the liveness and readiness probes.
        [HttpGet("startup")]
        public IActionResult CheckStartup()
        {
            // ApplicationStarted is a cancellation token that is triggered
            // after the ASP.NET Core host has completed startup.
            //
            // IsCancellationRequested becomes true after the application
            // has successfully started.
            bool applicationStarted =
                _applicationLifetime.ApplicationStarted.IsCancellationRequested;

            // If the application has not finished starting, report an unhealthy status.
            if (!applicationStarted)
            {
                // Writes a warning because the startup probe has failed.
                _logger.LogWarning(
                    "Startup health check failed because the application has not completed startup.");

                // Returns HTTP 503 Service Unavailable.
                // Kubernetes treats a non-success HTTP response as a failed probe.
                return StatusCode(
                    StatusCodes.Status503ServiceUnavailable,
                    new
                    {
                        // Indicates that the startup check failed.
                        Status = "Unhealthy",

                        // Identifies the type of health check.
                        Check = "Startup",

                        // Provides a readable explanation.
                        Message = "The application has not completed startup.",

                        // Records when the check was performed.
                        CheckedAtUtc = DateTimeOffset.UtcNow
                    });
            }

            // Debug level is used because Kubernetes may call this endpoint frequently.
            // This avoids creating an Information-level log entry for every successful
            // startup probe request.
            _logger.LogDebug(
                "Startup health check completed successfully.");

            // Returns HTTP 200 OK when application startup has completed.
            return Ok(new
            {
                // Indicates that the startup check succeeded.
                Status = "Healthy",

                // Identifies the type of health check.
                Check = "Startup",

                // Provides a readable success message.
                Message = "Product Management API has started successfully.",

                // Records when the check was performed.
                CheckedAtUtc = DateTimeOffset.UtcNow
            });
        }

        // ------------------------------------------------------------
        // Liveness Probe Endpoint
        // ------------------------------------------------------------

        // Handles:
        // GET /api/health/live
        //
        // Kubernetes uses this endpoint to determine whether the application
        // process is alive and responding.
        //
        // This endpoint intentionally does not check Azure SQL Database.
        // A temporary database failure should not cause Kubernetes to restart
        // an otherwise healthy application container.
        [HttpGet("live")]
        public IActionResult CheckLiveness()
        {
            // Writes a debug-level message for a successful liveness check.
            // Debug is used because Kubernetes calls this endpoint repeatedly.
            _logger.LogDebug(
                "Liveness health check completed successfully.");

            // Returns HTTP 200 OK.
            // Kubernetes treats this response as confirmation that
            // the application process is alive.
            return Ok(new
            {
                // Indicates that the liveness check succeeded.
                Status = "Healthy",

                // Identifies the type of health check.
                Check = "Liveness",

                // Provides a readable status message.
                Message = "Product Management API is running.",

                // Records when the check was performed.
                CheckedAtUtc = DateTimeOffset.UtcNow
            });
        }

        // ------------------------------------------------------------
        // Readiness Probe Endpoint
        // ------------------------------------------------------------

        // Handles:
        // GET /api/health/ready
        //
        // Kubernetes uses this endpoint to determine whether the application
        // is ready to receive user traffic.
        //
        // Unlike the liveness check, this endpoint verifies Azure SQL
        // Database connectivity because the API depends on the database
        // to process normal business requests.
        [HttpGet("ready")]
        public async Task<IActionResult> CheckReadiness(
            // Receives a cancellation token associated with the HTTP request.
            // The token can be triggered when the request is cancelled,
            // the client disconnects, or Kubernetes ends the probe request.
            CancellationToken cancellationToken)
        {
            try
            {
                // Attempts to establish a connection to the database.
                // CanConnectAsync does not run migrations or modify data.
                // It only verifies whether Entity Framework Core can connect
                // to the configured database.
                bool canConnectToDatabase =
                    await _dbContext.Database.CanConnectAsync(cancellationToken);

                // CanConnectAsync may return false without throwing an exception
                // when a database connection cannot be established.
                if (!canConnectToDatabase)
                {
                    // Writes a warning because the application is running
                    // but is not ready to process database-dependent requests.
                    _logger.LogWarning(
                        "Readiness health check failed because the application could not connect to Azure SQL Database.");

                    // Returns HTTP 503 Service Unavailable.
                    // Kubernetes marks the Pod as Not Ready and removes it
                    // from Service traffic until the readiness check succeeds.
                    return StatusCode(
                        StatusCodes.Status503ServiceUnavailable,
                        new
                        {
                            // Indicates that the readiness check failed.
                            Status = "Unhealthy",

                            // Identifies the type of health check.
                            Check = "Readiness",

                            // Indicates the database dependency is unavailable.
                            Database = "Unavailable",

                            // Provides a readable explanation.
                            Message = "The application cannot currently connect to Azure SQL Database.",

                            // Records when the check was performed.
                            CheckedAtUtc = DateTimeOffset.UtcNow
                        });
                }

                // Writes a debug-level message when the database is reachable.
                // Debug avoids filling the log files with frequent successful
                // readiness-probe messages.
                _logger.LogDebug(
                    "Readiness health check completed successfully. Azure SQL Database is available.");

                // Returns HTTP 200 OK because the API and its required
                // database dependency are available.
                return Ok(new
                {
                    // Indicates that the readiness check succeeded.
                    Status = "Healthy",

                    // Identifies the type of health check.
                    Check = "Readiness",

                    // Confirms that Azure SQL Database is reachable.
                    Database = "Available",

                    // Provides a readable success message.
                    Message = "Product Management API is ready to serve requests.",

                    // Records when the check was performed.
                    CheckedAtUtc = DateTimeOffset.UtcNow
                });
            }
            catch (OperationCanceledException)
                // Handles the exception only when the supplied cancellation
                // token caused the database operation to be cancelled.
                when (cancellationToken.IsCancellationRequested)
            {
                // Writes a warning because the readiness check did not complete.
                _logger.LogWarning(
                    "Readiness health check was cancelled.");

                // Returns HTTP 503 because readiness could not be confirmed.
                return StatusCode(
                    StatusCodes.Status503ServiceUnavailable,
                    new
                    {
                        // Indicates that the readiness check was unsuccessful.
                        Status = "Unhealthy",

                        // Identifies the type of health check.
                        Check = "Readiness",

                        // Database availability is unknown because the check
                        // was cancelled before it completed.
                        Database = "Unknown",

                        // Provides a readable explanation.
                        Message = "The readiness check was cancelled.",

                        // Records when the check was performed.
                        CheckedAtUtc = DateTimeOffset.UtcNow
                    });
            }
            catch (Exception exception)
            {
                // Handles unexpected errors such as:
                // - Incorrect database connection string
                // - Invalid SQL credentials
                // - Azure SQL firewall restrictions
                // - DNS resolution failures
                // - Network connectivity failures
                // - SQL server unavailability
                //
                // The exception object is included so Serilog can record
                // the exception message and stack trace.
                _logger.LogError(
                    exception,
                    "Readiness health check failed while connecting to Azure SQL Database.");

                // Returns HTTP 503 because the application cannot confirm
                // that it is ready to receive requests.
                return StatusCode(
                    StatusCodes.Status503ServiceUnavailable,
                    new
                    {
                        // Indicates that the readiness check failed.
                        Status = "Unhealthy",

                        // Identifies the type of health check.
                        Check = "Readiness",

                        // Indicates that the database is currently unavailable.
                        Database = "Unavailable",

                        // Returns a safe message without exposing internal
                        // exception details to the client.
                        Message = "The application is not ready to serve requests.",

                        // Records when the check was performed.
                        CheckedAtUtc = DateTimeOffset.UtcNow
                    });
            }
        }
    }
}
