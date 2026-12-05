using DI.Lab.Core;

namespace DI.Lab.Infra;

internal sealed class ServiceB : ICoreService
{
    public string Execute() => "Service B called!";
}