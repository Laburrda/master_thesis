using Shop.Application.Features.Orders;

namespace Shop.IntegrationTests
{
    // Pure unit tests (no database); kept here because this is the only test project.
    public class OrderIdGeneratorTests
    {
        [Fact]
        public void Matches_rfc_9562_reference_example()
        {
            // RFC 9562, appendix A.4: DNS namespace + "www.example.com".
            var id = OrderIdGenerator.CreateVersion5(
                new Guid("6ba7b810-9dad-11d1-80b4-00c04fd430c8"), "www.example.com");

            Assert.Equal(new Guid("2ed6657d-e927-568b-95e1-2665a8aea6a2"), id);
        }

        [Fact]
        public void Same_user_and_key_give_same_id()
        {
            Assert.Equal(OrderIdGenerator.From(1, "key-a"), OrderIdGenerator.From(1, "key-a"));
        }

        [Fact]
        public void Different_key_or_user_gives_different_id()
        {
            var id = OrderIdGenerator.From(1, "key-a");

            Assert.NotEqual(id, OrderIdGenerator.From(1, "key-b"));
            Assert.NotEqual(id, OrderIdGenerator.From(2, "key-a"));
        }

        [Fact]
        public void Id_is_version_5()
        {
            Assert.Equal(5, OrderIdGenerator.From(1, "key-a").Version);
        }
    }
}