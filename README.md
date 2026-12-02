# SQuickL

Utilitário leve para Windows (estilo Ditto) em **C# / .NET 10 (WinForms)** para consulta rápida somente leitura em **SQL Server**, acessível a qualquer momento por atalho global na bandeja do sistema (*System Tray*).

## Recursos principais

- **Acesso instantâneo (System Tray):** roda em segundo plano na bandeja, abre/oculta por atalho global (padrão `Ctrl + Shift + Q`), foca no editor SQL e oculta ao pressionar `Esc` ou perder foco (com opção **Fixar/Pin**).
- **Editor SQL estilo DBeaver Dark:** destaque de sintaxe para keywords, funções, tabelas, strings, números e comentários, além de **Intellisense simples** (`Tab` / `Enter` completa a palavra).
- **Somente leitura e segurança:** bloqueia comandos de escrita/DDL/execução (`INSERT`, `UPDATE`, `DELETE`, `DROP`, `ALTER`, `TRUNCATE`, `EXEC`, `OPENQUERY`, `OPENROWSET`, `OPENDATASOURCE`, `SELECT ... INTO` e hints de bloqueio como `UPDLOCK`/`XLOCK`/`HOLDLOCK`/`TABLOCK`), aplica limite configurável (`TOP N`, padrão `50`) e timeouts curtos.
  - **Recomendação (defesa em profundidade):** a validação léxica é client-side e `ApplicationIntent=ReadOnly` é opcional (atuando apenas no roteamento de réplicas em *AlwaysOn Availability Groups*). Em ambientes críticos ou de produção, configure a conexão com um login SQL dedicado que possua apenas a role `db_datareader` (sem permissões de escrita).
- **Cache local em JSON:** armazena o último resultado de cada query para abertura instantânea, exibindo data/hora e permitindo reexecução assíncrona (`F5`).
- **Grade rápida e cópia:** filtro instantâneo em memória em todas as colunas (`Ctrl + F`), duplo clique ou `Ctrl + C` para copiar célula(s) e `Ctrl + Shift + C` / menu de contexto para copiar linha em **TSV** ou **CSV**.
- **Segredos protegidos:** senhas e connection strings criptografadas localmente com **Windows DPAPI** (`%LocalAppData%\SQuickL\config.json`).

---

## Pré-requisitos (desenvolvimento)

- Windows 10 ou Windows 11 (x64)
- [.NET 10 SDK](https://dotnet.microsoft.com/download)

---

## Como clonar e executar

```powershell
git clone <URL_DO_REPOSITORIO>
cd SQuickL

# Restaurar, compilar e rodar os testes
dotnet test SQuickL.slnx --configuration Release

# Executar o aplicativo
dotnet run --project src\QuickSql.App\QuickSql.App.csproj
```

---

## Como gerar o instalador (`SQuickL-Setup.exe`)

Para gerar o executável standalone (`dist\publish\SQuickL.exe`) e o instalador (`dist\SQuickL-Setup.exe`):

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\installer\Build-Installer.ps1
```

O instalador instala em `%LocalAppData%\Programs\SQuickL` (sem exigir permissão de administrador), cria atalhos no Menu Iniciar/Área de Trabalho e registra o desinstalador no Windows.

---

## Atalhos de teclado

| Atalho | Ação |
|---|---|
| `Ctrl + Shift + Q` *(configurável)* | Abre ou oculta o SQuickL |
| `F5` ou `Ctrl + Enter` | Executa a consulta (ou o trecho selecionado) |
| `Tab` / `Enter` | Aceita a sugestão do autocomplete |
| `Ctrl + Space` | Abre o autocomplete manualmente |
| `Ctrl + F` | Foca no filtro instantâneo da grade |
| `Ctrl + E` | Volta o foco para o editor SQL |
| `Ctrl + S` | Salva a query atual |
| `Ctrl + C` / Duplo clique | Copia célula(s) selecionada(s) |
| `Ctrl + Shift + C` | Copia linha(s) selecionada(s) em TSV |
| `Esc` | Fecha autocomplete ou oculta a janela |

---

## Dados locais do usuário

Nenhuma credencial ou resultado é salvo na pasta do repositório. Tudo fica isolado em:

- `%LocalAppData%\SQuickL\config.json` — conexões (DPAPI), queries salvas e preferências
- `%LocalAppData%\SQuickL\cache\` — resultados cacheados em JSON
- `%LocalAppData%\SQuickL\schema\` — cache leve de tabelas/colunas por conexão e banco
