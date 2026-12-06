# Amber

[![CI](https://github.com/Zardakus/Amber/actions/workflows/ci.yml/badge.svg)](https://github.com/Zardakus/Amber/actions/workflows/ci.yml) [![NuGet](https://img.shields.io/nuget/v/Zardakus.Amber)](https://www.nuget.org/packages/Zardakus.Amber)

[English](README.md) · **Português**

Amber é uma CLI .NET que gera **testes de caracterização** (xUnit) para código C# legado com um LLM. Ela nunca modifica o código que analisa. Quando um teste gerado falha, a Amber ajusta a asserção ao comportamento observado, nunca o código de produção. Ela só entrega testes que compilam, passam de forma determinística e verificam algo de verdade.

<p align="center"><img src="docs/demo.svg" alt="amber generate em ServicoFerias: 16 testes entregues, 100% de cobertura de linhas e branches, mutation score de 80,6%"></p>

## Por quê

Antes de refatorar ou migrar uma classe legada, você quer uma rede de segurança: testes que registram o que o código faz *hoje*, certo ou errado. Escrever esses testes à mão é lento. Pedir a um LLM é rápido, mas os testes muitas vezes não compilam, verificam o que o modelo *acha* que o código deveria fazer, ou não verificam nada.

A Amber mantém o LLM e acrescenta o que falta. Ela compila e roda cada teste num sandbox, corrige asserções que falham para o valor observado, recusa correções que mudam as entradas do teste e descarta testes triviais, instáveis ou dependentes de cultura. Ela também diz quais métodos não podem ser testados sem refatoração, e por quê.

## Instalação

```bash
dotnet tool install -g Zardakus.Amber
```

Requer o SDK do .NET 10. O projeto analisado precisa ser SDK-style e ter como alvo o .NET 8 ou superior. Para rodar as suas próprias mudanças, use um clone: `dotnet run --project src/Amber.Cli -- <comando>` roda a mesma CLI.

## Primeiros passos

### `amber analyze`: o que dá para testar, e por que não

```bash
amber analyze --project samples/LegacyPayroll/LegacyPayroll.csproj --class LegacyPayroll.Ponto.ControlePonto
```

```
Methods: 4 (1 testable, 3 not testable)
  [not testable] public string RegistrarEntrada(int funcionarioId)
                   clock: Reads the system clock: DateTime.Now at Ponto/ControlePonto.cs:9
  [not testable] public bool EstaAtrasado(TimeSpan horarioPrevisto)
                   clock: Reads the system clock: DateTime.Now at Ponto/ControlePonto.cs:15
  [not testable] public bool EhDiaUtil()
                   clock: Reads the system clock: DateTime.Today at Ponto/ControlePonto.cs:43 (via ObterHoje)
  [testable    ] public decimal CalcularHorasExtras(TimeSpan entrada, TimeSpan saida, TimeSpan jornada)
```

Nenhum LLM é chamado. Opções: `--method <nome>`, `--context` (mostra o contexto do prompt), `--format json`, `--rules <arquivo>` (substitui as [regras de dependência embutidas](src/Amber.Analysis/Rules/default-rules.json)).

### `amber generate`: testes que compilam e passam

Por padrão a Amber roda sem custo, no **plano gratuito do Gemini**. Crie uma chave em [aistudio.google.com/apikey](https://aistudio.google.com/apikey) (não precisa de cobrança) e guarde-a:

```bash
dotnet user-secrets set GEMINI_API_KEY <chave> --id amber-cli   # ou export GEMINI_API_KEY=...
amber generate --project samples/LegacyPayroll/LegacyPayroll.csproj --class LegacyPayroll.Calculos.CalculadoraInss
```

O arquivo de testes vai para `amber-output/<Classe>Tests.cs`, com `<Classe>Tests.report.md` e `.report.json` ao lado. Copie o arquivo de testes para o seu projeto de testes. Acrescente `--dry-run` para ver a análise e o tamanho estimado dos prompts sem chamar o LLM, e `--mutation` para medir os testes também com o Stryker.NET.

| Provedor | Como | Observações |
|---|---|---|
| `gemini` (padrão) | `GEMINI_API_KEY`; `--model` padrão `gemini-4-hydrogen` | Plano gratuito. **O Google pode usar o conteúdo do plano gratuito para melhorar seus produtos**: não envie código que você não pode compartilhar. |
| `ollama` | `--provider ollama --model <nome>` (depois de `ollama pull <nome>`) | Local e offline. Endpoint `http://localhost:11434/v1/`, mude com `--base-url`. |
| `anthropic` | `ANTHROPIC_API_KEY`; `--model` padrão `claude-opus-5-5` | API paga. |

Outras opções: `--method`, `--output`, `--batch-size` (métodos por prompt, padrão 3), `--effort Low|Medium|High|ExtraHigh`, `--max-fix-rounds` (padrão 3), `--max-tokens` (padrão 200.000), `--runs` (padrão 3), `--no-coverage`, `--keep-sandbox`.

## Resultados

A Amber no sample inteiro com o `gemini-4-hydrogen` (plano gratuito). As respostas do modelo vêm de uma execução ao vivo em 29/11/2026, gravadas em [`tests/recordings`](tests/recordings) e reproduzidas pelo pipeline atual, que mediu a cobertura e a mutação:

| Classe | Métodos testáveis | Testes gerados | Entregues | Convergência | Corrigidos sem o LLM | Corrigidos pelo LLM | Cobertura de linhas | Cobertura de branches | Mutation score | Tokens | Tempo |
|---|---|---|---|---|---|---|---|---|---|---|---|
| `CalculadoraInss` | 2/2 | 13 | 13 | 100% | 0 | 0 | 100% | 100% | 85.3% | 2,270 | 38s |
| `CalculadoraIrrf` | 2/2 | 13 | 13 | 100% | 0 | 0 | 100% | 100% | 86.4% | 2,385 | 33s |
| `ServicoFerias` | 2/2 | 16 | 16 | 100% | 0 | 0 | 100% | 100% | 80.6% | 4,397 | 49s |
| `ValidadorCpf` | 3/3 | 17 | 17 | 100% | 0 | 0 | 100% | 95.8% | 94.9% | 2,808 | 46s |
| `GeradorMatricula` | 1/3 | 5 | 5 | 100% | 0 | 0 | 36.4% | n/a | 33.3% | 1,692 | 40s |
| `ExportadorFolha` | 1/3 | 6 | 6 | 100% | 0 | 0 | 33.3% | 0% | 36.4% | 1,872 | 42s |
| `ControlePonto` | 1/4 | 6 | 6 | 100% | 0 | 0 | 44% | 66.7% | 44.4% | 1,746 | 1m 01s |
| **Total** | 12/19 | 76 | 76 | 100% | 0 | 0 | 81.8% | 93.6% | 79.8% | 17,170 | 5m 08s |

- **Todos os testes que o Gemini escreveu compilaram e passaram de primeira**, então esta execução não precisou de correções. O laço de correção e a guarda de Arrange/Act são exercitados por testes end-to-end com respostas escritas à mão ([`ScriptedPipelineTests`](tests/Amber.E2E.Tests/ScriptedPipelineTests.cs)).
- **Convergência** é a razão entre os testes entregues e os testes gerados que verificam algo. Aqui nada foi rejeitado como trivial, posto em quarentena ou deixado sem convergir.
- A cobertura e o mutation score contam os métodos que a Amber reporta como não testáveis (usam o relógio, arquivos, banco de dados ou `Random`), que nenhum teste gerado chama: por isso `GeradorMatricula`, `ExportadorFolha` e `ControlePonto` ficam baixos.
- O tempo é por classe, com respostas reproduzidas: build, execução de cada teste 3 vezes, cobertura e testes de mutação. Uma execução ao vivo soma a latência do modelo.

Reproduza sem custo, a partir das respostas gravadas:

```bash
AMBER_LLM_MODE=replay AMBER_RECORDINGS_DIR=tests/recordings dotnet run --project eval/Amber.Evaluation -c Release
```

O workflow `Evaluate` roda a mesma avaliação ao vivo no Gemini (disparo manual, com `GEMINI_API_KEY` como secret do repositório) e grava as novas respostas.

## Como funciona

1. **Análise** (Roslyn, sem LLM). Cada método público é classificado como testável ou não testável. Um método que lê o relógio, o sistema de arquivos, um banco de dados, a rede, o `app.config`, o registro do Windows, `Random` ou `Guid.NewGuid`, ou que inicia um processo, diretamente ou por helpers privados, é reportado com a regra, o símbolo e a linha. As interfaces de que ele depende são mockadas com NSubstitute.
2. **Prompt** em lotes de métodos. O contexto traz o código dos métodos, o formato da classe e os construtores dos tipos que eles usam.
3. **Sandbox.** Um projeto xUnit temporário referencia o seu projeto. Todo teste é compilado e executado ali, nunca no seu repositório.
4. **Correção** dos testes que falham, só na asserção, como descrito abaixo.
5. **Filtros.** Testes triviais são rejeitados. Os testes que passam rodam de novo em processos novos, a última vez sob outra cultura.
6. **Entrega** de um único arquivo de testes, verificado mais uma vez, e dos relatórios, com cobertura (coverlet) e, opcionalmente, o mutation score (Stryker.NET).

### Como um teste que falha é corrigido

Um teste de caracterização registra o que o código faz *hoje*. Então, quando um teste discorda do código, quem muda é o teste:

| O que deu errado | O que a Amber faz |
|---|---|
| `Assert.Equal(80m, result)`, mas o código retornou `75.00` | Troca o literal pelo valor observado. **Sem chamar o LLM.** |
| `Assert.True` falhou, ou `Assert.IsType<A>` recebeu um `B` | Inverte a asserção, ou passa a esperar `B`. **Sem chamar o LLM.** |
| O teste não compila, o código lançou exceção, ou o valor não é um literal simples | Pede a correção ao LLM, continuando a mesma conversa. |
| A correção do LLM muda as entradas do teste (Arrange) ou a chamada (Act) | **Recusada** pela guarda de Arrange/Act: só o Assert pode mudar, ou a chamada pode ser envolvida em `Record.Exception` quando lança exceção. |
| Um valor corrigido muda na execução seguinte, ou o teste falha sob outra cultura | **Quarentena**, como não determinístico ou dependente de cultura, e nunca é entregue. |

Limites: `--max-fix-rounds` limita os pedidos de correção ao LLM por lote. `--max-tokens` é o orçamento da execução: quando acaba, nenhum lote ou correção novos começam, e o que já passou é entregue. `--runs` define quantas vezes um teste precisa passar, em processos separados.

### Testes que não verificam nada são rejeitados

Um teste que passa sem caracterizar nada é pior do que nenhum teste. Antes de qualquer build, e de novo depois do laço de correção, cada teste passa por seis verificações de sintaxe. Um teste é rejeitado se não tiver os marcadores `// Act`/`// Assert`, não tiver asserção, tiver só asserções constantes (`Assert.True(true)`, `Assert.Equal(x, x)`), só verificar nulo ou tipo, nunca ler o que o Act produziu, ou repetir o Arrange e o Act de outro teste. O relatório diz qual regra rejeitou.

### Cobertura não basta: testes de mutação

A cobertura diz quais linhas rodaram, não se algum teste perceberia uma mudança nelas. Com `--mutation`, o Stryker.NET altera o código da classe em pequenos pontos (`<=` vira `<`, `/` vira `*`, um bloco é removido) e roda os testes entregues contra cada alteração. No `ServicoFerias`, os testes cobrem 100% das linhas e dos branches, e mesmo assim o relatório lista as alterações que nenhum teste percebeu:

| Linha | Mutação | Original | Trocado por |
|---|---|---|---|
| 24 | Equality mutation | `faltas <= 14` | `faltas < 14` |
| 25 | Equality mutation | `faltas <= 23` | `faltas < 23` |
| 44 | Arithmetic mutation | `dias / 3` | `dias * 3` |

Nenhum teste fica no limite das faixas de faltas (exatamente 14 ou 23 faltas), e o limite de um terço nos dias de férias vendidos pode mudar sem que nenhum teste falhe. É aí que vale escrever um teste à mão antes de refatorar.

### O relatório

Toda execução grava `<Classe>Tests.report.md` e `<Classe>Tests.report.json`, mesmo quando nada foi entregue. Os dois saem do mesmo modelo, então nunca divergem. Exemplo do sample:

| | |
|---|---|
| Methods | 4 (1 testable, 3 not testable without refactoring) |
| Tests | 6 generated, **6 delivered** |
| Coverage | lines 44% (11/25), branches 66.7% (4/6) |
| Tokens | 886 in, 860 out (1,746 of 200,000 budget) |

O relatório também diz por que cada método não testável não é testável (`clock: DateTime.Today at Ponto/ControlePonto.cs:43 (via ObterHoje)`), o que aconteceu com cada teste rejeitado ou em quarentena, e a cobertura de cada método. Aqui, são os métodos não testáveis que puxam a cobertura para baixo. O coverlet e o Stryker.NET são instalados na pasta temporária no primeiro uso, em versões fixas, e nunca mexem nas suas ferramentas globais.

### Gravação e replay das chamadas ao LLM

`AMBER_LLM_MODE` escolhe como o modelo é acessado, e `AMBER_RECORDINGS_DIR` diz onde as respostas ficam:

| Modo | O que acontece |
|---|---|
| `live` (padrão) | Chama a API. |
| `record` | Chama a API e salva cada pedido e resposta em JSON. |
| `replay` | Responde só com respostas salvas: sem chave de API, sem custo. O CI roda os testes end-to-end assim. |

Cada gravação é identificada por um hash do pedido exato. Mudar um prompt muda o hash de propósito, para que a resposta antiga não seja reaproveitada num prompt novo.

## Por que o sample está em português

[`samples/LegacyPayroll`](samples/LegacyPayroll/README.md) é uma base de código fictícia de RH e folha de pagamento, escrita como código legado: `if`s aninhados, números mágicos, arredondamento de `decimal`, `DateTime.Now` no meio da regra de negócio. Os identificadores estão em português (INSS, IRRF, férias, CPF) porque é assim que o código legado brasileiro de verdade se parece, e porque isso mostra que a Amber não depende de nomes em inglês. Cada classe exercita um caminho do pipeline. As tabelas de impostos são inventadas: não as use numa folha de pagamento real.

## Limitações

- Só C# e xUnit. VB.NET é o primeiro item depois da v1.
- Uma classe por vez. Um script em volta de `--class` cobre um projeto inteiro.
- Projetos SDK-style com alvo .NET 8 ou superior. Projetos .NET Framework não são suportados.
- Métodos que dependem do relógio, do sistema de arquivos e afins são reportados, não simulados: torná-los testáveis é uma decisão de refatoração que a Amber deixa para você.
- Os prompts são ajustados para o modelo padrão do Gemini. Outros modelos funcionam pela mesma interface, com qualidade que depende do modelo.

## Estrutura do repositório

| Caminho | O que é |
|---|---|
| `src/Amber.Cli` | Ponto de entrada da linha de comando (`amber`), empacotado como .NET tool |
| `src/Amber.Analysis` | Carregamento Roslyn/MSBuild, classificação de dependências, contexto do prompt |
| `src/Amber.Generation` | Prompts, configuração do `IChatClient` (Microsoft.Extensions.AI: Gemini/Ollama pelo adaptador compatível com OpenAI, SDK da Anthropic), gravação/replay, leitura das respostas |
| `src/Amber.Verification` | Projeto sandbox, build e execução dos testes, corretor de asserções, guarda de Arrange/Act, filtro de testes triviais, cobertura, testes de mutação |
| `src/Amber.Core` | O pipeline do generate e o `--dry-run` |
| `src/Amber.Reporting` | Relatórios em Markdown e JSON, a tabela da avaliação |
| `eval/Amber.Evaluation` | Roda o pipeline no sample inteiro e gera as métricas acima |
| `tests/` | Testes unitários, testes de integração sobre o sample e testes end-to-end do pipeline com respostas gravadas |
| `samples/LegacyPayroll` | Código legado fictício de folha de pagamento, usado como demo e fixture de testes ([catálogo de casos](samples/LegacyPayroll/README.md)) |
| `docs/PRD.md` | Requisitos do produto (em inglês) |

As versões são publicadas com uma tag `vX.Y.Z`: o workflow `Release` testa, empacota, faz um smoke test do pacote e o publica no NuGet.org com Trusted Publishing (sem chave de API guardada).

## Licença

[MIT](LICENSE)
