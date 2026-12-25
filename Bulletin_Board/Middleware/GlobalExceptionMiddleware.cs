using Microsoft.AspNetCore.Mvc;
using System.Text.Json;

namespace Bulletin_Board.Middleware
{
    public sealed class GlobalExceptionMiddleware
    {
        private readonly RequestDelegate _next;
        private readonly ILogger<GlobalExceptionMiddleware> _logger;
        private readonly IHostEnvironment _environment;

        public GlobalExceptionMiddleware(
            RequestDelegate next,
            ILogger<GlobalExceptionMiddleware> logger,
            IHostEnvironment environment)
        {
            _next = next;
            _logger = logger;
            _environment = environment;
        }

        public async Task InvokeAsync(HttpContext context)
        {
            try
            {
                await _next(context);
            }
            catch (Exception ex)
            {
                if (context.Response.HasStarted)
                {
                    throw;
                }

                await HandleExceptionAsync(context, ex);
            }
        }

        private async Task HandleExceptionAsync(HttpContext context, Exception exception)
        {
            (int statusCode, string title, string detail) = exception switch
            {
                ArgumentOutOfRangeException ex => (
                    StatusCodes.Status400BadRequest,
                    "Bad Request",
                    ex.Message),
                ArgumentException ex => (
                    StatusCodes.Status400BadRequest,
                    "Bad Request",
                    ex.Message),
                UnauthorizedAccessException ex => (
                    StatusCodes.Status403Forbidden,
                    "Forbidden",
                    string.IsNullOrWhiteSpace(ex.Message) ? "Access denied." : ex.Message),
                KeyNotFoundException ex => (
                    StatusCodes.Status404NotFound,
                    "Not Found",
                    ex.Message),
                _ => (
                    StatusCodes.Status500InternalServerError,
                    "Internal Server Error",
                    _environment.IsDevelopment()
                        ? exception.ToString()
                        : "An unexpected error occurred.")
            };

            if (statusCode >= StatusCodes.Status500InternalServerError)
            {
                _logger.LogError(exception, "Unhandled exception processing {Method} {Path}",
                    context.Request.Method, context.Request.Path);
            }
            else
            {
                _logger.LogWarning(exception, "Handled {StatusCode} exception processing {Method} {Path}",
                    statusCode, context.Request.Method, context.Request.Path);
            }

            var problem = new ProblemDetails
            {
                Status = statusCode,
                Title = title,
                Detail = detail,
                Instance = context.Request.Path
            };

            context.Response.Clear();
            context.Response.StatusCode = statusCode;
            context.Response.ContentType = "application/problem+json";

            string payload = JsonSerializer.Serialize(problem, new JsonSerializerOptions
            {
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase
            });

            await context.Response.WriteAsync(payload);
        }
    }
}
