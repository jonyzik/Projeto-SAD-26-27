# Base de dados

O modelo EF Core está em `src/ParkWise.Infrastructure/Persistence/ParkWiseDbContext.cs` e aponta para SQL Server. Os nove critérios obrigatórios são dados de referência inseridos pela migração `InitialCreate`.

## Parques (`dev/parques`)

- `TechnologyParks` guarda nome (único), distrito, cidade, morada, descrição e preço mensal por m². `ParkEvaluations` guarda uma linha por critério: os 8 serviços com pontuação de 0 a 10 (**0 = o serviço não existe**) e o critério «preço», com o preço como valor informativo.
- O `Score` do critério «preço» é o preço em €/m^2, não uma pontuação de 0 a 10. Qualquer consulta que desaparece, compare ou normalize pontuações tem de excluir este critério (`CriterionKind.CompetitiveRentPerSquareMetre`), como o `EfScienceParkService.GetAsync` já faz.
- O critério de localização não tem pontuação: compara-se o distrito/cidade do parque com a preferência da empresa.
- A importação XML (RF4) valida o ficheiro com `database/parques.xsd` (embebido no assembly `ParkWise.Application`) e é tudo ou nada. Um parque com o mesmo nome é atualizado. Exemplo: `database/parques.xml`.
- Coordenadas (mapa): cada parque pode ter `<latitude>` e `<longitude>` (graus decimais, WGS84, até 6 casas), opcionais e sempre em conjunto. Uma importação sem coordenadas não apaga as que já existem. O mapa da pesquisa só mostra os parques que as têm.
- Serviços: `IScienceParkService` (criar, editar, obter), `IScienceParkImporter` (importar XML) e `IScienceParkCatalog` (pesquisa e comparação), com implementações EF Core registadas quando `PARKWISE_SQLSERVER_CONNECTION` está definida.
- **Registo e edição (RF3):** em «Pesquisar parques», o botão «Novo parque» abre o formulário; em «Detalhes do parque», o botão «Editar parque» abre-o já preenchido. O formulário usa o `IScienceParkService` (as mesmas validações da importação) e, com SQL Server configurado, guarda na base de dados. Em modo de demonstração mostra que a gravação precisa de SQL Server.

## Migrações

Não aplicar nenhuma migração sem confirmar o ambiente de destino. Para criar a base de dados local:

```powershell
dotnet tool install --global dotnet-ef
dotnet ef database update --project src/ParkWise.Infrastructure --startup-project src/ParkWise.Infrastructure
```

O `ParkWiseDbContextFactory` usa `PARKWISE_SQLSERVER_CONNECTION` ou, se não existir, `.\SQLEXPRESS` local. Esta fase não cria bases de dados automaticamente. Depois de alterar o modelo, verificar com `dotnet ef migrations has-pending-model-changes`.


## Cobertura de testes

Na raiz do repositório:

```
dotnet test ParkWise.sln --settings coverlet.runsettings --collect:"XPlat Code Coverage"
```

O ficheiro `coverlet.runsettings` exclui só o código gerado (migrações do EF Core e `obj/`). Cada projeto de testes escreve o seu `coverage.cobertura.xml` na pasta `TestResults`; para o total, juntar as linhas cobertas dos dois. Os testes da camada Infrastructure usam SQLite em memória e não precisam de SQL Server.
