using ProteoSM.Domain.Email;

namespace ProteoSM.Domain.Tests.Email;

public sealed class OutgoingMessageIdTests
{
    [Fact]
    public void Reply_headers_lead_back_to_the_delivery()
    {
        var first = Guid.CreateVersion7();
        var second = Guid.CreateVersion7();
        var header = $"<abc@mx.google.com> <{OutgoingMessageId.For(first)}>\r\n <{OutgoingMessageId.For(second).ToUpperInvariant()}>";

        Assert.Equal([first, second], OutgoingMessageId.ParseAll(header));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("<abc@mx.google.com>")]
    [InlineData("<not-a-guid@proteosm.mail>")]
    public void Foreign_ids_are_ignored(string? header) => Assert.Empty(OutgoingMessageId.ParseAll(header));
}
