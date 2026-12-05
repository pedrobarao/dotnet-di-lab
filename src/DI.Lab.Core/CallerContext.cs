namespace DI.Lab.Core;

public class CallerContext
{
    public string ClientId { get; private set; } = string.Empty;

    public void Set(string clientId)
    {
        ClientId = clientId;
    }
}