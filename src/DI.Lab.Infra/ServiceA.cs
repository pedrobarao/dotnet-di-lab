using DI.Lab.Core;

namespace DI.Lab.Infra;

internal sealed class ServiceA : ICoreService
{
    public string Execute() => "Service A called!";
}