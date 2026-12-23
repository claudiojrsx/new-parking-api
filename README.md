# Parking — Backend

Backend do **Parking**, plataforma de descoberta e gestão de estacionamentos em Santos:
**busca pública com mapa** para o motorista (sem login) e **área do dono** com
autenticação JWT, CRUD dos estacionamentos, preços, controle de vagas,
**foto de capa**, **horário de funcionamento estruturado** com cálculo de
**"aberto agora"** (que alimenta a página pública compartilhável do front),
**comodidades** com filtro/ordenação na busca e **recuperação de senha**
por link de e-mail.

## Stack e decisões

| Item | Escolha | Por quê |
|---|---|---|
| Runtime | **.NET 8 (LTS)** | Versão LTS amplamente disponível, suporte longo e estável no Visual Studio. |
| Arquitetura | Camadas `Api / Application / Domain / Infrastructure` | Separação clara sem overengineering (sem CQRS/MediatR). |
| Banco | SQL Server + EF Core 8 | Stack que você já domina; migration inicial já incluída. |
| Senha | BCrypt.Net-Next | Hash forte e simples, sem precisar do Identity inteiro. |
| Autenticação | JWT (Bearer), expiração de 12h | Simples para o Angular consumir. Só a área do dono exige login. |
| Busca pública | Filtros + distância haversine na Application | Sem migration nova: usa as tabelas que já existem. |
| Foto de capa | Upload multipart, arquivo em `wwwroot/uploads` servido como estático | Simples e sem serviço externo no dev; em produção, migrar para storage de objetos (S3/Azure Blob). |
| Horário / aberto agora | Tabela `OpeningHours` (um registro por dia da semana), cálculo no servidor em America/Sao_Paulo | Badge confiável na busca e no detalhe, inclusive virada de madrugada (18:00–02:00) e 24 horas. |
| Recuperação de senha | Token aleatório de 32 bytes, só o hash SHA-256 no banco, 1 hora, uso único; e-mail via SMTP (`System.Net.Mail`) | Sem Identity; em Development sem SMTP, o link sai no console da API para testar. |
| Validação | DataAnnotations nos DTOs + regras no Domain/Application | Pouca cerimônia, erro claro. |
| Exclusão | **Lógica** (`IsActive = false`) | Não perde histórico; some das listagens e da busca pública. |
| Documentação | Swagger/OpenAPI em Development, com botão Authorize | Testar tudo sem frontend. |

## Estrutura

```
Parking.sln
docker-compose.yml            # SQL Server local (dev)
database/InitialCreate.sql    # script idempotente da migration inicial
database/AddOpeningHours.sql  # script idempotente da migration do horário
database/AddAmenities.sql     # script idempotente da migration das comodidades
database/AddPasswordResetTokens.sql # script idempotente da migration da recuperação de senha
src/
  Parking.Api/                # Controllers, Program.cs, Swagger, middleware de erros
  Parking.Application/        # DTOs, interfaces, services (AuthService, ParkingLotService)
  Parking.Domain/             # Entidades e regras: User, ParkingLot, PriceTable, Availability, OpeningHour, Amenities, PasswordResetToken
  Parking.Infrastructure/     # EF Core (DbContext, configurações, migrations), repositórios, BCrypt, JWT, e-mail SMTP
```

Regras já aplicadas:

- E-mail único por conta; senha guardada só como hash BCrypt (nunca exposta nos DTOs).
- `AvailableSpots` sempre entre `0` e `TotalSpots`.
- Preços nunca negativos; valores em `decimal(10,2)`.
- Só o dono altera o próprio estacionamento. Registro de outro dono retorna **404**.
- A busca pública só mostra estacionamentos **ativos** e o DTO público **não expõe
  `OwnerId`** nem dados internos.
- Horário estruturado: 0 ou 7 registros (um por dia); fechado, 24 horas ou
  personalizado (virada de madrugada inclusa). Sem horário, `isOpenNow` vem `null`.

## Pré-requisitos

- [.NET SDK 8](https://dotnet.microsoft.com/download/dotnet/8.0) (confira com `dotnet --version`)
  ou Visual Studio 2022 com a workload ASP.NET.
- SQL Server seu, ou Docker Desktop para subir o SQL Server local do `docker-compose.yml`.

## Como rodar (sequência exata)

### 0. Se você já rodava o Parking: preserve sua configuração

O zip **não traz** `appsettings.Development.json` (é arquivo local, com a sua connection
string, e está no `.gitignore`). Antes de substituir a pasta antiga pela nova, guarde o
seu `src/Parking.Api/appsettings.Development.json` e copie ele de volta para o mesmo
lugar na pasta nova. Assim sua connection string e sua `Jwt:Key` continuam valendo e
você não precisa reconfigurar nada. **Nesta etapa (recuperação de senha)
há migration nova** (`AddPasswordResetTokens`, tabela dos tokens do link de
redefinição): depois de substituir a pasta e copiar o
`appsettings.Development.json` de volta, rode uma vez, na raiz do backend:

```powershell
dotnet ef database update --project src\Parking.Infrastructure --startup-project src\Parking.Api
```

Ele lê a mesma connection string do seu arquivo preservado e só aplica o que falta
(as migrations já aplicadas não rodam de novo). Alternativa sem dotnet-ef: o
script idempotente `database/AddPasswordResetTokens.sql` no SSMS, no banco
`ParkingDb`. Nada muda nos dados atuais — é uma tabela nova, vazia. Para
testar a recuperação de senha sem serviço de e-mail, não precisa configurar
nada: em Development sem SMTP, o link de redefinição é impresso no console
da API (ver a seção **Recuperação de senha**). Se o seu
`appsettings.Development.json` preservado ainda não tem as seções `App` e
`Email`, tudo bem: valem os padrões do `appsettings.json` (front em
`http://localhost:4200`, SMTP desligado).

### 1. Configuração (só na primeira vez, sem arquivo preservado)

Copie `src/Parking.Api/appsettings.Development.example.json` para
`src/Parking.Api/appsettings.Development.json` e ajuste **só esse arquivo**:

- `ConnectionStrings:DefaultConnection`: aponte para o seu SQL Server, num banco
  `ParkingDb` (ex.: `Server=<seu-servidor>;Database=ParkingDb;User Id=<usuario>;Password=<senha>;TrustServerCertificate=True`,
  ou LocalDB com `Trusted_Connection=True`).
- `Jwt:Key`: troque o placeholder por uma chave sua de 32+ caracteres.
- `App:FrontendUrl` e `Email:*` (recuperação de senha): os padrões já servem
  para testar — sem SMTP, o link sai no console da API em Development. Para
  enviar e-mail de verdade, veja a seção **Recuperação de senha**.

Nunca commite nem compartilhe esse arquivo. Em produção, use as variáveis de ambiente
`ConnectionStrings__DefaultConnection` e `Jwt__Key`.

### 2. Banco (só na primeira vez)

Com Docker, na raiz do projeto: `docker compose up -d` (SQL Server em `localhost,1433`).
Nesse caso a connection string do passo 1 fica
`Server=localhost,1433;Database=ParkingDb;User Id=sa;Password=<senha de dev do docker-compose.yml>;TrustServerCertificate=True`
(a senha está no próprio `docker-compose.yml` e é só para desenvolvimento local).
Sem Docker, use o seu SQL Server com a connection string do passo 1.

Aplique a migration inicial (lê a mesma connection string do passo 1):

```powershell
dotnet tool install --global dotnet-ef --version 8.0.11   # só na primeira vez
dotnet ef database update --project src\Parking.Infrastructure --startup-project src\Parking.Api
```

Alternativas: `Update-Database` no Package Manager Console do Visual Studio, ou o script
idempotente `database/InitialCreate.sql` direto no SSMS, num banco `ParkingDb` já criado.

### 3. Rodar a API (perfil http, porta 5096)

```powershell
dotnet run --project src\Parking.Api --launch-profile http
```

A API sobe em **http://localhost:5096** e o Swagger em http://localhost:5096/swagger
(os endpoints públicos aparecem lá, sem cadeado). No Visual Studio, rode o projeto
**Parking.Api** escolhendo o perfil `http`. O CORS já libera o front em
`http://localhost:4200`, e em Development não há redirect para https (ele quebraria o
preflight do navegador).

### 4. Conferir a busca pública

```bash
curl "http://localhost:5096/public/parking-lots"
curl "http://localhost:5096/public/parking-lots?latitude=-23.9608&longitude=-46.3336&radiusKm=2&onlyAvailable=true"
```

> No PowerShell, use `curl.exe` (o `curl` puro é alias do `Invoke-WebRequest`).

O estacionamento que você já cadastrou aparece na busca **se estiver ativo**. Confira a
latitude/longitude dele: o formulário vem com o centro de Santos (-23.9608, -46.3336)
como padrão — se o cadastro ficou com essa coordenada mas o estacionamento é em outro
lugar, edite o cadastro com a coordenada certa para o pino cair no ponto correto do mapa.

## Endpoints

| Método | Rota | Auth | Descrição |
|---|---|---|---|
| GET | `/public/parking-lots` | — | **Busca pública** de estacionamentos ativos (filtros abaixo) |
| GET | `/public/parking-lots/{id}` | — | Detalhe público de um estacionamento ativo |
| POST | `/auth/register` | — | Cria a conta do dono e retorna o JWT |
| POST | `/auth/login` | — | Autentica e retorna o JWT |
| POST | `/auth/forgot-password` | — | Pede o link de redefinição (sempre 200 genérico) |
| POST | `/auth/reset-password` | — | Redefine a senha com o token do link (uso único) |
| POST | `/parking-lots` | Bearer | Cria estacionamento (com preços e vagas) |
| GET | `/parking-lots` | Bearer | Lista os estacionamentos ativos do dono |
| GET | `/parking-lots/{id}` | Bearer | Detalhe de um estacionamento do dono |
| PUT | `/parking-lots/{id}` | Bearer | Edita dados, preços e total de vagas |
| DELETE | `/parking-lots/{id}` | Bearer | Exclusão lógica (`IsActive = false`) |
| PATCH | `/parking-lots/{id}/availability` | Bearer | Atualiza as vagas livres |
| POST | `/parking-lots/{id}/photo` | Bearer | Envia/substitui a foto de capa (multipart, campo `file`) |
| DELETE | `/parking-lots/{id}/photo` | Bearer | Remove a foto de capa e apaga o arquivo |
| GET | `/` | — | Health check simples |

### Busca pública — parâmetros (todos opcionais)

| Parâmetro | Exemplo | Comportamento |
|---|---|---|
| `search` | `search=gonzaga` | Casa nome, endereço ou bairro, sem diferenciar maiúsculas nem acentos (`sao` acha "São"). |
| `neighborhood` | `neighborhood=Centro` | Filtra pelo bairro (também sem acento/caixa). |
| `latitude` + `longitude` | `latitude=-23.9608&longitude=-46.3336` | Devem vir juntas. Preenche `distanceKm` e ordena do mais perto para o mais longe. |
| `radiusKm` | `radiusKm=2` | Exige coordenadas; maior que 0 e no máximo 100. Filtra pela distância. |
| `onlyAvailable` | `onlyAvailable=true` | Só estacionamentos com vagas livres > 0. |
| `onlyOpenNow` | `onlyOpenNow=true` | Só abertos agora pelo horário cadastrado (America/Sao_Paulo). Sem horário cadastrado fica fora. |
| `amenities` | `amenities=covered,pix` | Comodidades exigidas, separadas por vírgula, lógica **E** (precisa ter todas). Códigos: `covered`, `cameras`, `valet`, `motorcycles`, `evCharging`, `accessible`, `pix`, `creditCard`. Código desconhecido retorna 400. |
| `sort` | `sort=priceAsc` | Ordenação: `distance`, `priceAsc`, `priceDesc` (preço = primeira hora) ou `name`. Omitido mantém o padrão (distância com coordenadas, nome sem). Valor inválido retorna 400. |

Sem coordenadas e sem `sort`, a lista vem ordenada por nome e `distanceKm` vem `null`. Cada item traz
id, nome, endereço, bairro, latitude/longitude, telefone, WhatsApp, horário, foto,
tabela de preços, disponibilidade (total/livres/atualizado em), `weeklyHours`
(horário estruturado, segunda a domingo), `isOpenNow` (`true`/`false`/`null` sem
horário), `openingStatusLabel` (ex.: "Aberto agora · fecha às 22:00"),
`todayHoursLabel`, `amenities` (códigos das comodidades) e `distanceKm` — sem `OwnerId`. O detalhe
`GET /public/parking-lots/{id}` aceita `latitude`+`longitude` opcionais para
preencher `distanceKm`, e retorna 404 para id inexistente ou inativo.

Erros de negócio e de parâmetro retornam JSON simples: `{ "error": "mensagem" }`
(400 regra/validação, 401 credenciais, 404 não encontrado, 409 conflito). Ex.: só
`latitude` sem `longitude`, ou `radiusKm` sem coordenadas, retorna 400 explicando.
Erro de validação de campo de formulário retorna o formato padrão do ASP.NET Core.

## Exemplos da área do dono

Registrar: `POST /auth/register` com `{ "name", "email", "password" }` retorna
`{ token, expiresAt, user }`. Com o token (`Authorization: Bearer <token>`), criar
estacionamento é `POST /parking-lots`:

```json
{
  "name": "Estacionamento Gonzaga",
  "address": "Av. Ana Costa, 100 - Gonzaga, Santos/SP",
  "neighborhood": "Gonzaga",
  "latitude": -23.9679,
  "longitude": -46.3289,
  "phone": null,
  "whatsApp": "5513999999999",
  "weeklyHours": [
    { "dayOfWeek": 1, "opensAt": "08:00", "closesAt": "22:00", "isClosed": false, "is24Hours": false },
    { "dayOfWeek": 2, "opensAt": "08:00", "closesAt": "22:00", "isClosed": false, "is24Hours": false },
    { "dayOfWeek": 3, "opensAt": "08:00", "closesAt": "22:00", "isClosed": false, "is24Hours": false },
    { "dayOfWeek": 4, "opensAt": "08:00", "closesAt": "22:00", "isClosed": false, "is24Hours": false },
    { "dayOfWeek": 5, "opensAt": "08:00", "closesAt": "22:00", "isClosed": false, "is24Hours": false },
    { "dayOfWeek": 6, "opensAt": "08:00", "closesAt": "13:00", "isClosed": false, "is24Hours": false },
    { "dayOfWeek": 0, "opensAt": null, "closesAt": null, "isClosed": true, "is24Hours": false }
  ],
  "amenities": ["covered", "cameras", "pix", "creditCard"],
  "priceTable": { "firstHour": 15.00, "additionalHour": 8.00, "dailyRate": 60.00, "monthlyRate": 350.00 },
  "totalSpots": 40,
  "availableSpots": 40
}
```

`availableSpots` é opcional na criação (assume o `totalSpots`). Atualizar vagas livres:
`PATCH /parking-lots/<ID>/availability` com `{ "availableSpots": 37 }`.

## Horário de funcionamento e "aberto agora"

O horário é **estruturado**: um registro por dia da semana na tabela `OpeningHours`
(migration `AddOpeningHours`). No payload de criação/edição ele vai como
`weeklyHours` (exemplo acima): `dayOfWeek` segue o enum do .NET (**0 = domingo …
6 = sábado**) e cada dia é **fechado** (`isClosed`), **24 horas** (`is24Hours`) ou
**personalizado** com `opensAt`/`closesAt` em `"HH:mm"`. Fechar antes de abrir é
**virada de madrugada** (abre 18:00, fecha 02:00 = fecha às 2h do dia seguinte, e o
cálculo cobre a madrugada). Abertura igual ao fechamento não vale (use 24 horas).

Semântica do campo: `weeklyHours` **omitido/null** não mexe no horário salvo (na
criação, nasce sem horário); **lista vazia** remove o horário; **lista com os 7
dias** substitui a semana inteira. Horário inválido retorna 400 `{ "error": "..." }`
em português. O campo texto livre `openingHours` ("Seg a sáb, 7h às 22h") virou
**legado**: a coluna e o campo continuam existindo por compatibilidade, o front não
edita mais, omitir na edição preserva o texto atual — e ele **não** alimenta o
"aberto agora".

O cálculo roda **no servidor**, no fuso **America/Sao_Paulo** (não no fuso da
máquina que hospeda a API, nem no do navegador de quem visita). As respostas do dono
e as públicas trazem `weeklyHours`, `isOpenNow` (`null` = horário não informado, sem
badge), `openingStatusLabel` ("Aberto agora · fecha às 22:00", "Fechado · abre
amanhã às 08:00", "Aberto 24 horas"…) e `todayHoursLabel`. A busca pública aceita
`onlyOpenNow=true` combinável com os outros filtros; sem horário cadastrado, o
estacionamento fica fora desse filtro.

Para conferir na mão: cadastre um horário que **cobre a hora atual** (ex.: hoje
00:00–23:59) e veja `isOpenNow: true` em `GET /public/parking-lots`; depois edite
para um horário fora da hora atual (ou fechado hoje) e veja virar `false` com o
rótulo da próxima abertura.

> Correção (23/12/2026): salvar horário pela primeira vez num estacionamento
> que ainda não tinha horário gerava `DbUpdateConcurrencyException` — o
> `OpeningHour` nasce com `Id` preenchido e, adicionado só pela navegação de
> um estacionamento já rastreado, o EF Core o marcava como `Modified`
> (UPDATE) em vez de `Added` (INSERT). A correção marca os registros novos
> explicitamente via `IParkingLotRepository.AddOpeningHours`
> (`db.OpeningHours.AddRange`), chamado pelo `ParkingLotService` quando a
> coleção estava vazia. Sem migration nova.

## Comodidades

Cada estacionamento pode oferecer comodidades de uma **lista fechada** de 8
itens, gravadas como enum de flags (`Amenities`) numa coluna `int` de
`ParkingLots` (migration `AddAmenities`) — sem tabela de junção para uma lista
pequena e estável, e o filtro da busca vira um AND de bits. Na API elas vão e
voltam como **códigos**: `covered` (coberto), `cameras` (câmeras), `valet`
(manobrista), `motorcycles` (aceita moto), `evCharging` (carregador de carro
elétrico), `accessible` (acessível), `pix` (aceita Pix) e `creditCard` (aceita
cartão). Os rótulos em português são responsabilidade do front.

No payload de criação/edição, `amenities` é lista de códigos: **omitido/null**
na edição não mexe no conjunto salvo (na criação, nasce sem nenhuma); **lista
vazia** limpa todas; **lista preenchida** substitui o conjunto. Código
desconhecido retorna 400 `{ "error": "..." }` nomeando o código e listando os
válidos. As respostas do dono e as públicas trazem `amenities` (lista de
códigos, vazia quando nenhuma).

Na busca pública, `amenities=covered,pix` filtra com lógica **E** (precisa ter
todas as pedidas) e combina com os demais filtros; `sort` ordena por
`distance`, `priceAsc`, `priceDesc` (preço = primeira hora) ou `name`.

## Foto de capa

Cada estacionamento tem **uma foto de capa**, enviada pelo dono:

```bash
curl -X POST "http://localhost:5096/parking-lots/<ID>/photo" \
  -H "Authorization: Bearer <token>" \
  -F "file=@capa.jpg"
```

- Formatos aceitos: **JPEG, PNG ou WebP**, até **5 MB**. A API confere extensão,
  content-type e a assinatura do arquivo (magic bytes); formato ou tamanho inválido
  retorna 400 `{ "error": "..." }`. Só o dono envia/remove (outro dono: 404).
- O arquivo fica em `src/Parking.Api/wwwroot/uploads/parking-lots/<ID>/<guid>.jpg`
  (pasta criada automaticamente, fora do Git e do zip) e é servido pela própria API.
  O `photoUrl` salvo e retornado nos DTOs (dono e público) é o **caminho relativo**
  `/uploads/parking-lots/<ID>/<guid>.jpg` — o front monta a URL absoluta a partir da
  base da API. Substituir a foto apaga o arquivo antigo; `DELETE .../photo` limpa o
  `photoUrl` e apaga o arquivo. Editar o estacionamento (PUT) **não** mexe na foto:
  ela só muda pelos endpoints `/photo` (o campo `photoUrl` saiu do payload de
  criação/edição, que antes aceitava uma URL digitada).
- Em produção, o disco local não escala (e some em deploy): o caminho é trocar a
  implementação de `IPhotoStorage` por storage de objetos (S3/Azure Blob), sem mudar
  os endpoints nem o front.

## Seed de estacionamentos de exemplo

Para ver busca, mapa, fotos e "aberto agora" com volume, há um seed de
demonstração com **12 estacionamentos fictícios** espalhados por Santos
(Gonzaga, Boqueirão, Centro, Vila Mathias, Encruzilhada, Ponta da Praia,
Aparecida, Embaré, José Menino e Campo Grande), com preços, vagas e horários
variados (comercial, 24 horas, virada de madrugada, fechado no domingo, um sem
horário informado, alguns lotados e comodidades variadas — cobertos, câmeras,
manobrista, moto, carregador elétrico, acessível, Pix e cartão). Nomes, números e vagas são inventados;
telefone/WhatsApp vêm vazios e nenhum exemplo tem foto (aparece o placeholder
do front — você pode subir fotos logado como demo).

É comando explícito, **nunca automático** na subida normal, e só roda em
Development (fora dele, recusa com mensagem e exit code 1). Com a API parada,
na raiz do backend:

```powershell
dotnet run --project src\Parking.Api --launch-profile http -- --seed
```

Ele popula o banco, imprime o resumo (criados × já existiam × comodidades
preenchidas) e encerra sem subir o servidor. É **idempotente**: rodar de novo
não duplica nada — o usuário demo é localizado pelo e-mail e cada
estacionamento por nome + bairro — e **não sobrescreve** edições que você
tenha feito nos exemplos (vagas, fotos, horários, comodidades); apenas
completa o que estiver faltando. Os 12 exemplos já nascem com comodidades
variadas; se você rodou o seed antes desta etapa, rodar de novo **preenche as
comodidades** dos exemplos que estiverem sem nenhuma, sem tocar nos que já
tiverem alguma.

Os exemplos pertencem a um dono demo separado da sua conta:

- **E-mail:** `demo@parking.local`
- **Senha:** `Parking123!`

Entre no front com ele para editar vagas/fotos/horários dos exemplos. É conta
de **demonstração local**: apague ou troque a senha antes de qualquer uso real,
e nunca exponha essa senha fora da sua máquina.

Para remover os exemplos: entre como demo e exclua os estacionamentos pelo
painel (exclusão lógica), ou, se quiser apagar de vez, rode no SSMS — primeiro
os filhos, depois os estacionamentos e o usuário:

```sql
DECLARE @demo uniqueidentifier = (SELECT Id FROM Users WHERE Email = 'demo@parking.local');
DELETE o FROM OpeningHours o JOIN ParkingLots p ON p.Id = o.ParkingLotId WHERE p.OwnerId = @demo;
DELETE t FROM PriceTables t JOIN ParkingLots p ON p.Id = t.ParkingLotId WHERE p.OwnerId = @demo;
DELETE a FROM Availabilities a JOIN ParkingLots p ON p.Id = a.ParkingLotId WHERE p.OwnerId = @demo;
DELETE FROM ParkingLots WHERE OwnerId = @demo;
DELETE FROM Users WHERE Id = @demo;
```

Nada disso roda automaticamente; o SQL acima é só referência manual.

## Recuperação de senha

Fluxo "esqueci minha senha" do dono, em dois endpoints:

- `POST /auth/forgot-password` com `{ "email" }` — responde **sempre 200**
  com a mesma mensagem genérica ("Se houver uma conta com esse e-mail, você
  receberá um link para redefinir a senha."), **exista ou não a conta** (sem
  enumeração de usuários; só e-mail malformado retorna 400 de validação).
  Se a conta existir, gera um token e envia o link
  `{App:FrontendUrl}/redefinir-senha?token=...`.
- `POST /auth/reset-password` com `{ "token", "newPassword" }` — valida o
  token, aplica a **mesma política de senha do cadastro** (8 a 100
  caracteres), troca o hash BCrypt e responde 200. **Não loga
  automaticamente**: o dono entra com a senha nova. Token inexistente,
  expirado ou já usado retorna 400 `{ "error": "..." }` genérico, sem
  distinguir o motivo.

Segurança do token: 32 bytes de aleatoriedade criptográfica em base64url;
no banco (tabela `PasswordResetTokens`, migration `AddPasswordResetTokens`)
fica **só o hash SHA-256** — o valor cru só existe no link. Validade de
**1 hora**, **uso único**, e um novo pedido **invalida os links anteriores**
ainda não usados da conta (trocar a senha também invalida qualquer outro
link pendente). Limite simples de pedidos: no máximo **3 tokens gerados por
conta a cada 15 minutos**; acima disso a resposta continua o mesmo 200
genérico, só não gera token novo nem invalida o que já existe.

### Testar sem serviço de e-mail (padrão em Development)

Sem SMTP configurado (`Email:Host` vazio) e em **Development**, nenhum
e-mail é tentado: o link de redefinição é **impresso no console da API**,
com destaque. Para testar o fluxo inteiro na sua máquina:

1. Suba a API no perfil `http` e o front (`npm start`).
2. No login, clique em **Esqueci minha senha**, informe o e-mail da conta e
   envie (a tela mostra a mensagem genérica).
3. Olhe o **console da API**: copie o link
   `http://localhost:4200/redefinir-senha?token=...` e abra no navegador.
4. Defina a nova senha, salve e entre com ela.

Fora de Development sem SMTP, o link **nunca** vai para log — só um aviso de
que o SMTP não está configurado (e a resposta continua o 200 genérico).

### Ligar o SMTP de verdade

Preencha a seção `Email` **só no seu `appsettings.Development.json`** (local,
fora do Git e do zip) — ou use variáveis de ambiente (`Email__Host`,
`Email__Password` etc.) em produção. A seção `App:FrontendUrl` é a URL
pública do front usada no link (em dev, `http://localhost:4200`; se testar
pelo ngrok e quiser o link apontando para o túnel, troque temporariamente
pela URL do túnel, sem barra no final).

Exemplos (placeholders no `appsettings.Development.example.json`):

- **Gmail**: `Host` `smtp.gmail.com`, `Port` 587, `UseSsl` `true`,
  `Username` o seu e-mail, `Password` uma **senha de app** do Google (não a
  senha da conta; exige verificação em duas etapas ativada), `From` o seu
  e-mail.
- **Mailtrap** (testes; captura o e-mail sem entregar): `Host`
  `sandbox.smtp.mailtrap.io`, `Port` 2525, `Username`/`Password` da caixa de
  entrada do Mailtrap, `From` qualquer endereço de teste.
- **Produção**: um serviço transacional (Resend, SendGrid, Amazon SES etc.)
  com as credenciais dele, e `App:FrontendUrl` no domínio real.

O e-mail vai em português, texto simples + HTML simples no tema
(azul-petróleo/champanhe), com o link, o aviso de expiração em 1 hora e o
"se não foi você, ignore". Falha de envio não muda a resposta do
forgot-password (continua o 200 genérico) e é registrada em log **sem o
link** — confira o log da API se o e-mail não chegar.

## Próximos passos

- Polimento mobile e PWA para instalar no celular.
- Em produção, foto em storage de objetos (S3/Azure Blob) e deploy com domínio/HTTPS.
