using System.Diagnostics.CodeAnalysis;
using Microsoft.AspNetCore.Mvc;
using Shop.Api.Common.Contracts.Errors;

namespace Shop.Api.Common.Controllers
{
    // Header validation and error shapes shared by the POST /orders controllers of both variants.
    // Abstract, so MVC does not treat it as a controller of its own.
    public abstract class OrderCommandControllerBase : ControllerBase
    {
        public const int MaxIdempotencyKeyLength = 64;

        protected bool TryValidateHeaders(
            long? userId,
            string? idempotencyKey,
            out long validUserId,
            out string validKey,
            [NotNullWhen(false)] out IActionResult? error)
        {
            validUserId = 0;
            validKey = string.Empty;
            error = null;

            if (userId is null)
                error = MissingHeaderError("Header X-User-Id is required.");
            else if (string.IsNullOrWhiteSpace(idempotencyKey))
                error = MissingHeaderError("Header Idempotency-Key is required.");
            else if (userId <= 0)
                error = ValidationError("X-User-Id must be greater than 0.");
            else if (idempotencyKey.Length > MaxIdempotencyKeyLength)
                error = ValidationError($"Idempotency-Key must be at most {MaxIdempotencyKeyLength} characters.");

            if (error is not null)
                return false;

            validUserId = userId!.Value;
            validKey = idempotencyKey!;
            return true;
        }

        protected BadRequestObjectResult MissingHeaderError(string message) =>
            BadRequest(new ErrorResponse(new ErrorDetails(ErrorCodes.MissingHeader, message)));

        protected BadRequestObjectResult ValidationError(string message) =>
            BadRequest(new ErrorResponse(new ErrorDetails(ErrorCodes.ValidationError, message)));

        protected UnprocessableEntityObjectResult IdempotencyKeyReusedError() =>
            UnprocessableEntity(new ErrorResponse(new ErrorDetails(
                ErrorCodes.IdempotencyKeyReused,
                "Idempotency-Key was already used with a different request body.")));
    }
}
