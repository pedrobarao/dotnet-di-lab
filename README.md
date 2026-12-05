# dotnet-di-lab

Laboratório prático sobre o container de injeção de dependências do .NET. Cada cenário é uma API mínima, executável, focada numa decisão que aparece em produção: quem resolve, com qual tempo de vida, e em que momento do request.

O primeiro cenário implementa o padrão **Strategy** com **keyed services**. Ele serve quando a borda HTTP já sabe quem está chamando e o restante da aplicação deve receber a implementação certa sem `if` no endpoint.

| | |
| --- | --- |
| Runtime | .NET 10 |
| Estilo | Minimal API |
| Cenário atual | Strategy selecionada pelo header `Client-Id` |

## O que este laboratório exercita

O container do .NET não escolhe regras de negócio. Ele entrega o objeto certo no escopo certo, se o registro contar essa história com precisão.

Aqui a história é esta:

1. A borda lê `Client-Id` e grava a identidade num serviço **scoped**.
2. O endpoint pede apenas `ICoreService`.
3. Uma factory, também scoped, consulta essa identidade e devolve a estratégia registrada com a chave correspondente.

O endpoint permanece estável. Um chamador novo entra como uma classe nova e uma linha de registro.

## Cenário 1 — Strategy quando o chamador já é conhecido

`ServiceA` e `ServiceB` implementam a mesma porta. A diferença entre elas é qual cliente da API está do outro lado da requisição.

```text
POST /execute
Client-Id: CallerA   →  "Service A called!"
Client-Id: CallerB   →  "Service B called!"
```

Um `Client-Id` sem estratégia registrada faz a factory lançar `InvalidOperationException`. O contrato fica explícito: chamador desconhecido não cai num comportamento default silencioso.

### Por que Strategy cabe aqui

O padrão Strategy isola algoritmos intercambiáveis atrás de uma abstração. Neste laboratório o “algoritmo” é o comportamento de `Execute()` e o critério de troca é a identidade do cliente, já disponível antes do handler rodar.

Isso é diferente de um roteamento em que o próprio cliente escolhe a URL da operação. Aqui a operação é uma só (`POST /execute`). O que muda é a política aplicada àquele chamador: um parceiro, um canal, um tenant, um produto.

Enquanto a identidade chega na borda — header, claim, API key resolvida num middleware — o keyed service evita que o handler vire um switch que cresce a cada contrato novo.

### Como a requisição atravessa o container

```mermaid
sequenceDiagram
    participant Cliente
    participant Middleware
    participant CallerContext
    participant Endpoint as POST /execute
    participant Factory as ICoreService (factory)
    participant Estrategia as ServiceA ou ServiceB

    Cliente->>Middleware: POST /execute<br/>Client-Id: CallerA
    Middleware->>CallerContext: Set("CallerA")
    Middleware->>Endpoint: next()
    Endpoint->>Factory: resolve ICoreService
    Factory->>CallerContext: lê ClientId
    Factory->>Estrategia: GetKeyedService("CallerA")
    Estrategia-->>Cliente: Service A called!
```

A ordem é parte do desenho. A factory só lê `CallerContext` no momento em que o endpoint pede `ICoreService`. Nesse instante o middleware já gravou o header no escopo da requisição.

### As três peças

**Porta** — `ICoreService` em `DI.Lab.Core`. O endpoint e qualquer consumidor futuro dependem dela. As estratégias ficam `internal` em `DI.Lab.Infra`: a API não referencia `ServiceA` nem `ServiceB`.

**Contexto do chamador** — `CallerContext`, registrado como scoped em `AddCore`. Um scoped vive o tempo de um request. Duas requisições simultâneas não compartilham o mesmo `ClientId`.

**Composição** — `AddInfrastructure` faz dois registros distintos para a mesma abstração:

```csharp
services.AddKeyedScoped<ICoreService, ServiceA>("CallerA");
services.AddKeyedScoped<ICoreService, ServiceB>("CallerB");

services.AddScoped<ICoreService>(sp =>
{
    var caller = sp.GetRequiredService<CallerContext>();
    return sp.GetKeyedService<ICoreService>(caller.ClientId)
           ?? throw new InvalidOperationException(
               $"Caller not supported: {caller.ClientId}");
});
```

Os registros chaveados são as estratégias. O registro sem chave é a porta que o endpoint enxerga. `GetKeyedService` consulta o dicionário do container com o valor que o middleware colocou em `CallerContext`.

Keyed services existem desde o .NET 8 (`AddKeyedScoped`, `GetKeyedService`). A factory em volta deles existe para o consumidor continuar pedindo `ICoreService`, sem conhecer a chave.

### Decisões que valem a pena defender

| Decisão | Efeito |
| --- | --- |
| `CallerContext` scoped | A identidade pertence a um request. Um singleton seria compartilhado entre requisições concorrentes e o `ClientId` de um cliente vazaria para o outro. |
| Estratégias também scoped | A factory scoped resolve a chave no escopo atual. O tempo de vida da estratégia acompanha o request que a escolheu. |
| Factory no composition root | A regra “qual implementação para qual cliente” fica em `InfraExtensions`, ao lado dos outros registros. O handler não resolve `IServiceProvider` na mão. |
| Middleware antes do endpoint | `CallerContext.Set` roda no pipeline, com o `HttpContext` em mãos. Quando o model binding pede `ICoreService`, a chave já está preenchida. |
| Falha explícita para chave ausente | Chamador sem estratégia vira exceção na composição, no primeiro uso. O bug aparece no request errado, com o `ClientId` na mensagem. |

### O que observar no depurador

1. Coloque um breakpoint no middleware e outro dentro da factory de `AddInfrastructure`.
2. Envie `Client-Id: CallerA`.
3. Confirme que `Set` acontece antes da factory ler `ClientId`.
4. Inspecione o `IServiceProvider` do request: o `CallerContext` dessa requisição é outra instância da requisição seguinte.
5. Repita com `CallerB` e com um valor qualquer para ver a exceção da chave ausente.

O ponto didático é o instante da resolução. O container não “sabe” o header. Ele só executa a factory no escopo em que o middleware já escreveu.

## Estrutura

```text
src/
  DI.Lab.Api/     borda HTTP: pipeline, middleware, endpoint
  DI.Lab.Core/    porta ICoreService, CallerContext, AddCore
  DI.Lab.Infra/   ServiceA, ServiceB e a composição keyed
```

`DI.Lab.Core` referencia apenas as abstrações de configuration e de DI. `DI.Lab.Infra` referencia o Core e registra as implementações. `DI.Lab.Api` é o composition root do host: chama `AddCore` e `AddInfrastructure` e não escolhe estratégia.

```mermaid
flowchart LR
    subgraph Api
        MW[Middleware]
        EP["POST /execute"]
    end
    subgraph Core
        CC[CallerContext]
        PORTA[ICoreService]
    end
    subgraph Infra
        FACTORY[Factory scoped]
        SA["ServiceA · CallerA"]
        SB["ServiceB · CallerB"]
    end
    MW --> CC
    EP --> PORTA
    PORTA --> FACTORY
    FACTORY --> CC
    FACTORY --> SA
    FACTORY --> SB
```

## Como executar

Requisito: SDK do [.NET 10](https://dotnet.microsoft.com/download).

```bash
dotnet run --project src/DI.Lab.Api --launch-profile http
```

A API sobe em `http://localhost:5038`. O perfil `https` usa `https://localhost:7254` e a mesma porta HTTP.

```bash
curl -X POST http://localhost:5038/execute -H "Client-Id: CallerA"
curl -X POST http://localhost:5038/execute -H "Client-Id: CallerB"
```

O arquivo `src/DI.Lab.Api/DI.Lab.Api.http` repete essas duas chamadas. Ajuste `@DI.Lab.Api_HostAddress` para a URL que o `dotnet run` imprimir.

O documento OpenAPI fica em `/openapi/v1.json`.

## Próximos cenários

O repositório começa por este caso porque ele junta três ideias que costumam ser estudadas separadas: tempo de vida, resolução tardia e seleção de implementação. Os próximos exemplos entram no mesmo host, cada um com um endpoint ou um registro que dá para executar e quebrar de propósito.

| Cenário | O que deve ficar óbvio ao final |
| --- | --- |
| Lifetimes e captive dependency | Por que um singleton que recebe um scoped prende o escopo errado, e como o analyzer avisa. |
| Options e named options | Configuração tipada por chamador, validada na subida da aplicação. |
| Decorators | Cross-cutting (log, métrica, política) em volta de `ICoreService` sem alterar a estratégia. |
| `IHttpClientFactory` | Clientes HTTP nomeados, lifetime do handler e o custo de criar `HttpClient` na mão. |
| Hosted services | O que o container cria fora de um request, e qual lifetime faz sentido nesse mundo. |
| Validação do grafo | `ValidateOnBuild` e `ValidateScopes` como rede de proteção do composition root. |

Sugestões de cenário novo são bem-vindas via issue, desde que caibam num exemplo pequeno o bastante para ler numa sentada.

## Referências

- [Injeção de dependências no ASP.NET Core](https://learn.microsoft.com/aspnet/core/fundamentals/dependency-injection)
- [Keyed services](https://learn.microsoft.com/dotnet/core/extensions/dependency-injection#keyed-services)
- [Service lifetimes](https://learn.microsoft.com/dotnet/core/extensions/dependency-injection#service-lifetimes)
- Gamma, Helm, Johnson, Vlissides. *Design Patterns* — Strategy
