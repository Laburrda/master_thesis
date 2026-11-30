using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Shop.Application.Features.Orders
{
    // Order identity is derived from the idempotency key, so a retried request gets the same orderId
    // without any lookup (also before the event-driven worker has processed the order).
    // Name-based UUID version 5 (RFC 9562, section 5.5).
    public static class OrderIdGenerator
    {
        // Never change the namespace or the name format: existing orderIds would stop matching their keys.
        private static readonly Guid OrderNamespace = new("e2070483-5996-4be8-af61-ad2e98e8a970");

        public static Guid From(long userId, string idempotencyKey) =>
            CreateVersion5(OrderNamespace, string.Create(CultureInfo.InvariantCulture, $"{userId}:{idempotencyKey}"));

        public static Guid CreateVersion5(Guid namespaceId, string name)
        {
            var nameBytes = Encoding.UTF8.GetBytes(name);
            var input = new byte[16 + nameBytes.Length];

            // RFC 9562 hashes the namespace in network byte order (big-endian), not .NET's internal layout.
            namespaceId.TryWriteBytes(input, bigEndian: true, out _);
            nameBytes.CopyTo(input, 16);

            // SHA-1 is required by the UUIDv5 standard; it serves as a deterministic mix here, not as security.
            var hash = SHA1.HashData(input);

            hash[6] = (byte)((hash[6] & 0x0F) | 0x50); // version 5
            hash[8] = (byte)((hash[8] & 0x3F) | 0x80); // RFC 9562 variant

            return new Guid(hash.AsSpan(0, 16), bigEndian: true);
        }
    }
}