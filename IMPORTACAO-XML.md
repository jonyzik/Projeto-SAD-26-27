# Importação de parques a partir de XML

Este guia mostra como criar a base de dados e importar `database/parques.xml` para a aplicação ParkWise. Depois da importação, os parques aparecem na pesquisa, na comparação e nas simulações.

> Sem a variável `PARKWISE_SQLSERVER_CONNECTION` a aplicação corre em **modo de demonstração**, com parques fictícios, e o botão de importação não grava nada. Os passos abaixo são para usar a base de dados real.

## Pré-requisitos

- SDK .NET 10 (`dotnet --version`)
- SQL Server Express (ou LocalDB) a correr na máquina
- Ferramenta do Entity Framework, instalada uma só vez:

```powershell
dotnet tool install --global dotnet-ef
```

## Passo a passo

Todos os comandos correm na **raiz do repositório**, no **mesmo PowerShell**, porque a variável de ambiente só vale para essa janela.

### 1. Definir a ligação à base de dados

```powershell
$env:PARKWISE_SQLSERVER_CONNECTION = "Server=.\SQLEXPRESS;Database=ParkWiseApp;Trusted_Connection=True;TrustServerCertificate=True;"
```

O nome da base de dados (`Database=ParkWiseApp`) é livre, mas tem de ser o mesmo em todos os comandos deste guia. Se a instância tiver outro nome (por exemplo LocalDB), muda o `Server=`:
`Server=(localdb)\MSSQLLocalDB;Database=ParkWiseApp;Trusted_Connection=True;TrustServerCertificate=True;`

### 2. Criar a base de dados e as tabelas

```powershell
dotnet ef database update --project src/ParkWise.Infrastructure --startup-project src/ParkWise.Infrastructure
```

Cria a base `ParkWiseApp`, aplica as migrações e insere os critérios de avaliação. Só é preciso repetir quando houver migrações novas.

### 3. Abrir a aplicação (no mesmo PowerShell)

```powershell
dotnet run --project src/ParkWise.App/ParkWise.App.csproj
```

Faz login e abre **Pesquisar parques**.

### 4. Importar o XML

1. Clica em **Importar XML**.
2. Escolhe `database/parques.xml`.
3. Aparece a mensagem *«Importação concluída: 10 parque(s) criado(s) e 0 atualizado(s)»* e a lista passa a mostrar os parques.

Se importares o mesmo ficheiro outra vez, os parques com o mesmo nome são **atualizados**, não duplicados.

### 5. Confirmar na base de dados (opcional)

```powershell
sqlcmd -S .\SQLEXPRESS -d ParkWiseApp -E -Q "SELECT Name, District, City, MonthlyRentPerSquareMetre FROM TechnologyParks ORDER BY Name"
```

Também podes abrir a tabela `TechnologyParks` no SQL Server Management Studio.

## Formato do XML

O ficheiro é validado com `database/parques.xsd`. Cada `<parque>` tem, por esta ordem:

| Campo | Regra |
| --- | --- |
| `nome` | obrigatório, único |
| `distrito` | obrigatório, um dos distritos (ou Açores/Madeira) da lista do XSD |
| `cidade` | obrigatório |
| `morada`, `descricao` | opcionais |
| `precoM2` | obrigatório, positivo, até 2 casas decimais (€/m²) |
| `criterios` | 8 pontuações de 0 a 10: `rececionista`, `wifi`, `salasReunioes`, `estacionamento`, `transportesPublicos`, `cantina`, `lazer`, `climatizacao` |

Nas pontuações, **0 significa que o serviço não existe**.

## Voltar ao modo de demonstração

```powershell
$env:PARKWISE_SQLSERVER_CONNECTION = $null
dotnet run --project src/ParkWise.App/ParkWise.App.csproj
```

## Recomeçar do zero (só em bases locais)

```powershell
dotnet ef database drop --project src/ParkWise.Infrastructure --startup-project src/ParkWise.Infrastructure
dotnet ef database update --project src/ParkWise.Infrastructure --startup-project src/ParkWise.Infrastructure
```

