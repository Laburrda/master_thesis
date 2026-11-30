namespace Shop.Api.Common.Contracts.Errors
{
    // Values must match the API contract (section 6.1) exactly.
    public static class ErrorCodes
    {
        public const string ValidationError = "VALIDATION_ERROR";
        public const string MissingHeader = "MISSING_HEADER";
        public const string ProductNotFound = "PRODUCT_NOT_FOUND";
        public const string OrderNotFound = "ORDER_NOT_FOUND";
        public const string IdempotencyKeyReused = "IDEMPOTENCY_KEY_REUSED";
        public const string InternalError = "INTERNAL_ERROR";
    }
}
