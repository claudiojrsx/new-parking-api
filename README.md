# Maré — Backend

> **Marca:** o produto se chama **Maré** — *Veja como a cidade está agora* (antes, Parking). Internamente o código mantém os nomes históricos Parking (projetos, rotas `/parking-lots`, tabelas, pastas e zips) de propósito, para não quebrar banco nem instalações existentes; renomear o código é etapa separada e opcional.

Backend do **Maré**, plataforma de descoberta e gestão de **locais** para
várias cidades — **estacionamentos, quiosques de praia, bares, pizzarias,
cafés, estúdios de beleza, sorveterias, padarias e perfumarias** (campo
`type`): **busca pública com mapa** (sem login) e **área do dono** com
autenticação JWT, CRUD dos locais, preços/vagas (estacionamento) ou faixa de
preço/movimento ao vivo (demais tipos), **galeria de fotos** (até 8, a
primeira é a capa), **horário de funcionamento estruturado** com cálculo de
**"aberto agora"** (que alimenta a página pública compartilhável do front),
**comodidades** com filtro/ordenação na busca, **cardápio** (no estúdio de
beleza, lista de serviços; na perfumaria, catálogo de produtos com estoque; categorias e itens ordenados, com foto e destaque), **câmeras dos
locais** (HLS/snapshot público ou privado, qualquer tipo), **agenda de
eventos e happy hour** (únicos ou semanais, janela pública de 14 dias e
filtro "acontecendo hoje"), **métricas do
dono**, **avaliações dos usuários** e **recuperação de senha** por link de
e-mail.
As rotas e tabelas mantêm os nomes históricos (`/parking-lots`,
`/public/parking-lots`, tabela `ParkingLots`) para todos os tipos — ver a
seção **Tipos de local (multi-tipo)**.

## Stack e decisões

| Item | Escolha | Por quê |
|---|---|---|
| Runtime | **.NET 8 (LTS)** | Versão LTS amplamente disponível, suporte longo e estável no Visual Studio. |
| Arquitetura | Camadas `Api / Application / Domain / Infrastructure` | Separação clara sem overengineering (sem CQRS/MediatR). |
| Banco | **SQL Server (padrão) ou PostgreSQL** + EF Core 8 | SQL Server é a stack que você já domina e continua o padrão local; PostgreSQL é a variante gratuita (Oracle Cloud Always Free, VM ARM — a imagem do SQL Server não roda em ARM). Um modelo só, migrations separadas por provider — ver a seção **Banco de dados: SQL Server ou PostgreSQL**. |
| Senha | BCrypt.Net-Next | Hash forte e simples, sem precisar do Identity inteiro. |
| Autenticação | JWT (Bearer), expiração de 12h | Simples para o Angular consumir. Só a área do dono exige login. |
| Busca pública | Filtros + distância haversine na Application | Sem migration nova: usa as tabelas que já existem. |
| Galeria de fotos | Upload multipart (até 8 fotos, a primeira é a capa), arquivos em `wwwroot/uploads` servidos como estáticos | Simples e sem serviço externo no dev; em produção, migrar para storage de objetos (S3/Azure Blob). |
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
database/AddParkingLotEvents.sql # idem, migration das métricas do dono
database/PostgresInitialCreate.sql   # idem, migration inicial do PostgreSQL
database/PostgresAddParkingLotEvents.sql # idem, métricas no PostgreSQL
database/AddReviews.sql       # idem, migration das avaliações dos usuários
database/PostgresAddReviews.sql # idem, avaliações no PostgreSQL
database/AddParkingLotPhotos.sql # idem, migration da galeria de fotos
database/PostgresAddParkingLotPhotos.sql # idem, galeria no PostgreSQL
database/AddPlaceTypes.sql    # idem, migration multi-tipo (quiosques/bares)
database/PostgresAddPlaceTypes.sql # idem, multi-tipo no PostgreSQL
database/AddMenu.sql          # idem, migration do cardápio (quiosques/bares)
database/PostgresAddMenu.sql  # idem, cardápio no PostgreSQL
database/AddPlaceCameras.sql  # idem, migration das câmeras dos locais
database/PostgresAddPlaceCameras.sql # idem, câmeras no PostgreSQL
database/AddPostalCode.sql    # idem, migration do CEP do local
database/PostgresAddPostalCode.sql # idem, CEP no PostgreSQL
database/AddCoupons.sql       # idem, migration dos cupons dos locais
database/PostgresAddCoupons.sql # idem, cupons no PostgreSQL
database/AddVisitorAccount.sql # idem, migration da conta do visitante
database/PostgresAddVisitorAccount.sql # idem, conta do visitante no PostgreSQL
database/AddPlaceApproval.sql # idem, migration da aprovação de locais + bloqueio
database/PostgresAddPlaceApproval.sql # idem, aprovação de locais no PostgreSQL
database/AddOwnerAccess.sql  # idem, migration da validação de dono (com grandfather)
database/PostgresAddOwnerAccess.sql # idem, validação de dono no PostgreSQL
database/AddNotifications.sql # idem, migration da central de alertas
database/PostgresAddNotifications.sql # idem, central de alertas no PostgreSQL
database/AddPlaceEvents.sql   # idem, migration da agenda de eventos (+ NotifyEvents)
database/PostgresAddPlaceEvents.sql # idem, agenda de eventos no PostgreSQL
database/AddLoyaltyPoints.sql # idem, migration dos pontos de fidelidade
database/PostgresAddLoyaltyPoints.sql # idem, pontos no PostgreSQL
database/AddReservations.sql  # idem, migration das reservas de mesa/vaga
database/PostgresAddReservations.sql # idem, reservas no PostgreSQL
database/AddPushSubscriptions.sql # idem, migration dos avisos push no celular
database/PostgresAddPushSubscriptions.sql # idem, avisos push no PostgreSQL
database/AddStudioBooking.sql   # idem, agenda do estúdio de beleza
database/PostgresAddStudioBooking.sql # idem, agenda do estúdio no PostgreSQL
database/AddUserAvatar.sql      # idem, foto de perfil do usuário (Users.AvatarUrl)
database/PostgresAddUserAvatar.sql # idem, foto de perfil no PostgreSQL
src/
  Parking.Api/                # Controllers, Program.cs, Swagger, middleware de erros
  Parking.Application/        # DTOs, interfaces, services (AuthService, ParkingLotService)
  Parking.Domain/             # Entidades e regras: User, UserFavorite, UserNotification, ParkingLot, PlaceType/LiveStatus, PriceTable, Availability, OpeningHour, Amenities, PasswordResetToken, ParkingLotEvent, Review, ParkingLotPhoto, MenuCategory, MenuItem, PlaceCamera, CouponCampaign, CouponClaim, PlaceEvent, PointTransaction, Reservation, PushSubscription
  Parking.Infrastructure/     # EF Core (DbContext, configurações, migrations), repositórios, BCrypt, JWT, e-mail SMTP, Web Push/VAPID
```

Regras já aplicadas:

- E-mail único por conta; senha guardada só como hash BCrypt (nunca exposta nos DTOs).
- `AvailableSpots` sempre entre `0` e `TotalSpots`.
- Preços nunca negativos; valores em `decimal(10,2)`.
- Só o dono altera o próprio local. Registro de outro dono retorna **404**.
- O **tipo** do local (`parking`/`beachKiosk`/`bar`) é definido na criação e
  **imutável**: editar com outro tipo retorna 400.
- A busca pública só mostra locais **ativos** e o DTO público **não expõe
  `OwnerId`** nem dados internos.
- Horário estruturado: 0 ou 7 registros (um por dia); fechado, 24 horas ou
  personalizado (virada de madrugada inclusa). Sem horário, `isOpenNow` vem `null`.

## Pré-requisitos

- [.NET SDK 8](https://dotnet.microsoft.com/download/dotnet/8.0) (confira com `dotnet --version`)
  ou Visual Studio 2022 com a workload ASP.NET.
- SQL Server seu, ou Docker Desktop para subir o SQL Server local do `docker-compose.yml`.
  (PostgreSQL é opcional — só para a variante gratuita Oracle; ver a seção
  **Banco de dados: SQL Server ou PostgreSQL**.)

## Como rodar (sequência exata)

### 0. Se você já rodava o Maré: preserve sua configuração

O zip **não traz** `appsettings.Development.json` (é arquivo local, com a sua connection
string, e está no `.gitignore`). Antes de substituir a pasta antiga pela nova, guarde o
seu `src/Parking.Api/appsettings.Development.json` e copie ele de volta para o mesmo
lugar na pasta nova. Assim sua connection string e sua `Jwt:Key` continuam valendo e
você não precisa reconfigurar nada. **Nesta etapa (conta do visitante) há migration nova nos dois
providers** — `AddVisitorAccount` (SQL Server `20261225205253`,
PostgreSQL `20261225205312`): ela cria a tabela `UserFavorites`
(favoritos sincronizados da conta) e adiciona a coluna opcional
`UserId` em `CouponClaims` e `Reviews` (vínculo do cupom/avaliação com
a conta, com índice único filtrado "um por conta"), sem apagar nem
alterar dado existente — cupons e avaliações anônimos de hoje ficam com
`UserId` nulo e continuam valendo só pelo aparelho. Aplique com o
comando `dotnet ef database update ... --context
SqlServerParkingDbContext` abaixo (ele lê a mesma connection string do
seu arquivo preservado e só aplica o que falta — inclusive a migration
dos cupons e as de etapas anteriores que ainda não tiver rodado; para
PostgreSQL, troque o contexto para `PostgresParkingDbContext`) ou pelo
script idempotente `database/AddVisitorAccount.sql` (PostgreSQL:
`database/PostgresAddVisitorAccount.sql`). Rodar o seed de novo
(`--seed`, seção **Seed de locais de exemplo**) continua seguro e
idempotente, sem duplicar nada. Ver a seção **Conta do visitante**.

**Preserve também suas fotos**: ao substituir a pasta do backend, guarde a
pasta `src/Parking.Api/wwwroot/uploads` atual e copie de volta para a pasta
nova — é lá que ficam os arquivos das fotos já enviadas (o zip não traz
uploads de ninguém).

Uma mudança de uso: como agora existem **dois contextos** no projeto
(`SqlServerParkingDbContext` e `PostgresParkingDbContext`), todo comando
`dotnet ef` precisa dizer qual contexto usar com `--context` — sem isso ele
para com "More than one DbContext was found". Para o seu banco de sempre:

```powershell
dotnet ef database update --project src\Parking.Infrastructure --startup-project src\Parking.Api --context SqlServerParkingDbContext
```

Ele lê a mesma connection string do seu arquivo preservado e só aplica o que falta
(as migrations já aplicadas não rodam de novo). Para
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
dotnet ef database update --project src\Parking.Infrastructure --startup-project src\Parking.Api --context SqlServerParkingDbContext
```

Alternativas: `Update-Database -Context SqlServerParkingDbContext` no Package Manager Console do Visual Studio, ou o script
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

O local que você já cadastrou aparece na busca **se estiver ativo** (cadastros
antigos são `type: "parking"`). Confira a latitude/longitude dele: o
formulário parte de um ponto padrão no mapa (-23.9608, -46.3336) — se o
cadastro ficou com essa coordenada mas o local é em outro lugar, edite o
cadastro e ajuste o pino (busca de endereço, sua localização ou arrastar)
para cair no ponto correto do mapa. Para ver só um tipo:
`curl "http://localhost:5096/public/parking-lots?type=beachKiosk"`.

## Endpoints

| Método | Rota | Auth | Descrição |
|---|---|---|---|
| GET | `/public/parking-lots` | — | **Busca pública** de locais ativos de todos os tipos (filtros abaixo; `type` recorta um tipo ou uma lista com OU) |
| GET | `/public/parking-lots/{id}` | — | Detalhe público de um local ativo (qualquer tipo) |
| GET | `/public/parking-lots/by-ids?ids=id1,id2` | — | Ativos de uma lista de ids (favoritos do aparelho; máx. 100, na ordem pedida) |
| GET | `/public/parking-lots/{id}/menu` | — | Cardápio/serviços público (estacionamento/inativo/inexistente = 404) |
| GET | `/public/parking-lots/{id}/weather` | — | Clima e condição do mar do quiosque (Open-Meteo, cache ~30 min; só quiosque ativo/aprovado, resto = 404; duas fontes fora = 503) — seção **Clima e condição do mar no quiosque** |
| GET | `/public/traffic/config` | — | Trânsito TomTom ligado no servidor? `{ enabled }` (sem chave = `false`, front esconde a camada) — seção **Trânsito TomTom** |
| GET | `/public/traffic/tiles/{flow\|incidents}/{z}/{x}/{y}.png` | — | Tile PNG de trânsito (proxy TomTom com cache ~2 min; zoom 0–22, fora da grade = 400; sem chave = 503, fonte fora = 502) — seção **Trânsito TomTom** |
| GET | `/public/traffic/drive-time?fromLat=&fromLng=&toLat=&toLng=` | — | Tempo de carro com trânsito `{ minutes, delayMinutes, distanceKm }` (TomTom Routing, cache ~5 min por grade; coordenada inválida/>600 km = 400; sem chave/fonte fora = 503) — seção **Trânsito TomTom** |
| GET | `/public/traffic/route?fromLat=&fromLng=&toLat=&toLng=` | — | Rota de carro com trânsito: resumo + `points` (linha `[lat,lng]`) + `steps` (passo a passo das manobras em pt-BR; `steps: null` = fonte sem instruções) — seção **Trânsito TomTom** |
| GET | `/public/traffic/reachable-range?lat=&lng=&minutes=5,10,15&mode=car` | — | Raio de alcance de carro (isócrona TomTom com trânsito): `{ mode, center, ranges: [{ minutes, boundary }] }`, só faixas 5/10/15; `mode=pedestrian` = 400 (fonte não calcula a pé) — seção **Trânsito TomTom** |
| GET | `/public/parking-lots/heatmap?maxAgeHours=&minLat=&maxLat=&minLng=&maxLng=` | — | **Mapa de calor de movimento**: pontos leves `{ id, type, latitude, longitude, intensity, source, liveStatus, updatedAt }` de locais aprovados com movimento recente/ocupação de vagas (cache ~1 min) — seção **Trânsito TomTom** |
| GET | `/public/parking-lots/{id}/night-plan?radiusKm=&limit=` | — | **Noite completa**: estacionamentos perto do destino (bar/quiosque/pizzaria/café/estúdio/sorveteria/padaria), ranqueados (aberto agora + vaga conhecida, distância, cupom/reserva) — seção **Noite completa** |
| GET | `/public/parking-lots/{id}/events` | — | Agenda pública de eventos: ocorrências dos ativos em 14 dias (hoje até hoje+13, America/Sao_Paulo; a de ontem ainda rolando entra) — seção **Agenda de eventos e happy hour** |
| GET | `/public/parking-lots/{id}/coupons` | — | Campanhas de cupom ativas na janela (esgotada marcada `exhausted`) — seção **Cupons** |
| POST | `/public/parking-lots/{id}/coupons/{campaignId}/claim` | — ou Bearer (header `X-Device-Token`) | Pega um cupom (um por aparelho/campanha; logado, um por conta e vincula — seção **Conta do visitante**; recompensa com `pointsCost` exige login e saldo — seção **Pontos e fidelidade**) |
| POST | `/public/coupons/status` | — | Status de até 100 códigos ("meus cupons"); desconhecidos omitidos |
| POST | `/auth/register` | — | Cria a conta e retorna o JWT; `accountType: "owner"` + `ownerRequest` nasce aguardando validação de dono — seção **Validação de dono de estabelecimento** |
| GET/PATCH | `/me` | Bearer | Perfil da conta (`id`, `name`, `email`, `createdAt`, `placesCount`, `ownerAccessStatus`, `canCreatePlaces`, `ownerRequest`, `plan`, `planExpiresAtUtc`, `planFeatures`, `avatarUrl`) / troca o nome — seções **Conta do visitante**, **Validação de dono de estabelecimento** e **Planos da Maré (gating)** |
| POST | `/me/owner-request` | Bearer | Visitante/recusado solicita acesso de dono (`{ establishmentName, placeType, city, phone }`) e volta para análise; devolve o perfil |
| GET | `/admin-api/owner-requests?status=pending\|approved\|rejected` | Bearer (admin) | Fila de solicitações de dono (omitido = `pending`, mais antigas primeiro) |
| POST | `/admin-api/owner-requests/{userId}/approve` · `/reject` | Bearer (admin) | Aprova/recusa (com `{ reason }` obrigatório) a solicitação de dono; avisa por e-mail |
| POST | `/admin-api/users/{id}/delete` | Bearer (admin) | Exclui a conta do usuário (irreversível; exige `{ confirmEmail }` igual ao e-mail da conta; admin não exclui a si mesmo nem outra conta administradora) |
| PUT | `/admin-api/places/{id}` | Bearer (admin) | **Edita qualquer local** (mesmo payload/validações do dono; não muda dono nem status de aprovação; auditoria no log) — seção **Edição de qualquer local pelo admin** |
| PUT | `/admin-api/users/{id}/plan` | Bearer (admin) | Atribui o plano da conta (`{ plan, planExpiresAtUtc }`; códigos `essential`/`plus`/`pro`/`multi`, validade opcional) — seção **Planos da Maré (gating)** |
| POST | `/me/avatar` | Bearer | Envia/troca a foto de perfil (multipart, campo `file`; JPEG/PNG/WebP até 5 MB, validação real; inválida = 400 e a atual fica); devolve o perfil atualizado com `avatarUrl` — seção **Conta do visitante** |
| DELETE | `/me/avatar` | Bearer | Remove a foto de perfil (`avatarUrl` volta a `null`), idempotente; devolve o perfil atualizado |
| POST | `/me/change-password` | Bearer | Troca a senha conferindo a atual; invalida links de recuperação pendentes |
| DELETE | `/me` | Bearer | Exclui a conta de verdade (com locais, exige `confirmDeletePlaces: true`, senão 409 com `placesCount`) |
| GET | `/me/export` | Bearer | Exporta os dados da conta num JSON (perfil com `avatarUrl`, favoritos, cupons, avaliações, locais, pontos, reservas) |
| GET/PUT/DELETE | `/me/favorites[/{parkingLotId}]` | Bearer | Favoritos sincronizados da conta (PUT/DELETE idempotentes; inativo aceito, inexistente 404) |
| POST | `/me/favorites/merge` | Bearer | Funde os favoritos do aparelho na conta (máx. 200 ids) e devolve a lista final |
| GET | `/me/coupons` | Bearer | Cupons vinculados à conta (mesmo formato/status do status em lote) |
| POST | `/me/coupons/merge` | Bearer | Funde os cupons do aparelho na conta (`{ deviceToken }`), sem roubar de outra conta |
| GET | `/me/reviews` | Bearer | Avaliações da conta, com nome do local (inclui ocultas, `isHidden`) |
| PATCH/DELETE | `/me/reviews/{id}` | Bearer | Edita/apaga a própria avaliação (alheia/anônima = 404) |
| POST | `/me/reviews/merge` | Bearer | Funde as avaliações do aparelho na conta (`{ deviceToken }`), sem roubar de outra conta |
| GET | `/me/notifications?take=50` | Bearer | Central de alertas: `{ items, unreadCount }`, recentes primeiro (teto 100) — seção **Alertas da Maré** |
| GET | `/me/notifications/unread-count` | Bearer | Só `{ unreadCount }` (badge do header) |
| POST | `/me/notifications/{id}/read` | Bearer | Marca um aviso como lido (idempotente; alheio = 404) e devolve `{ unreadCount }` |
| POST | `/me/notifications/read-all` | Bearer | Marca todos como lidos; devolve `{ unreadCount: 0 }` |
| GET | `/me/points` | Bearer | Pontos de fidelidade: `{ balance, transactions, rewards }` — seção **Pontos e fidelidade** |
| GET/PUT | `/me/notification-preferences` | Bearer | Preferências por categoria `{ coupons, movement, decisions, events, points, reservations }` (PUT exige os três primeiros; `events`/`points`/`reservations` omitidos preservam) |
| GET | `/me/push-subscriptions/config` | Bearer | Avisos push: `{ enabled, publicKey }` (sem VAPID no servidor: `enabled=false`, `publicKey=null`) — seção **Avisos push no celular** |
| POST | `/me/push-subscriptions` | Bearer | Registra assinatura push do aparelho (`{ endpoint, keys: { p256dh, auth }, userAgent? }`, upsert por endpoint; de outra conta passa a ser desta) → 204 |
| DELETE | `/me/push-subscriptions` | Bearer | Remove assinatura push (`{ endpoint }`), idempotente; alheia não remove nem vaza existência → 204 |
| POST | `/public/parking-lots/{id}/reservations` | Bearer | Pede reserva de mesa/vaga (exige login; nasce `pending`) — seção **Reserva de mesa e vaga** |
| GET | `/me/reservations` | Bearer | Reservas da conta (`{ items }`, próximas primeiro, depois histórico) |
| GET | `/me/owner-reservations?placeId=&status=&period=today\|upcoming\|past\|all&search=` | Bearer | Central de reservas do dono: reservas de todos os locais ativos da conta (`{ items, pendingCount, places }`, sem trava de plano) — seção **Reserva de mesa e vaga** |
| POST | `/me/reservations/{id}/cancel` | Bearer | Visitante cancela a própria reserva antes do início (alheia = 404) |
| GET | `/parking-lots/{id}/reservations?status=&date=` | Bearer | Reservas do local do dono, com `visitorName`/`visitorEmail` (outro dono = 404) |
| PUT | `/parking-lots/{id}/reservations/settings` | Bearer | Liga/desliga reservas e define a capacidade (`{ enabled, capacity }` 1–200) |
| POST | `/parking-lots/{id}/reservations/{reservationId}/confirm` · `/reject` · `/cancel` · `/complete` · `/no-show` | Bearer | Decisões do dono (recusar exige `{ reason }`; cancelar aceita motivo opcional) |
| POST | `/auth/login` | — | Autentica e retorna o JWT |
| POST | `/auth/forgot-password` | — | Pede o link de redefinição (sempre 200 genérico) |
| POST | `/auth/reset-password` | — | Redefine a senha com o token do link (uso único) |
| POST | `/parking-lots` | Bearer | Cria local do `type` pedido (estacionamento com preços/vagas; demais tipos com faixa/movimento) |
| GET | `/parking-lots` | Bearer | Lista os locais ativos do dono (todos os tipos) |
| GET | `/parking-lots/{id}` | Bearer | Detalhe de um local do dono |
| PUT | `/parking-lots/{id}` | Bearer | Edita dados (tipo imutável; preços/vagas ou faixa/movimento conforme o tipo) |
| DELETE | `/parking-lots/{id}` | Bearer | Exclusão lógica (`IsActive = false`) |
| PATCH | `/parking-lots/{id}/availability` | Bearer | Atualiza as vagas livres (só estacionamento; outro tipo = 400) |
| PATCH | `/parking-lots/{id}/live-status` | Bearer | Informa o movimento ao vivo (demais tipos; estacionamento = 400) |
| POST | `/parking-lots/{id}/photos` | Bearer | Adiciona fotos à galeria (multipart, campo `files`, uma ou várias; até 8 no total) |
| DELETE | `/parking-lots/{id}/photos/{photoId}` | Bearer | Remove uma foto da galeria (registro e arquivo) |
| PUT | `/parking-lots/{id}/photos/order` | Bearer | Reordena a galeria (`photoIds` com todas as fotos; a primeira vira a capa) |
| POST | `/parking-lots/{id}/photo` | Bearer | Atalho legado: envia/substitui só a capa (multipart, campo `file`) |
| DELETE | `/parking-lots/{id}/photo` | Bearer | Atalho legado: remove só a capa (a próxima assume) |
| GET | `/parking-lots/{id}/menu` | Bearer | Cardápio/serviços do dono (estacionamento = 400) — seção **Cardápio** |
| POST/PUT/DELETE | `/parking-lots/{id}/menu/categories[/{categoryId}]` | Bearer | Categorias do cardápio (criar/renomear/excluir com cascata) |
| PUT | `/parking-lots/{id}/menu/categories/order` | Bearer | Reordena as categorias (`categoryIds` com todas) |
| POST | `/parking-lots/{id}/menu/categories/{categoryId}/items` | Bearer | Cria item no fim da categoria (preço 0 = "consultar") |
| PUT/DELETE | `/parking-lots/{id}/menu/items/{itemId}` | Bearer | Edita (pode mover de categoria) / exclui item |
| PUT | `/parking-lots/{id}/menu/categories/{categoryId}/items/order` | Bearer | Reordena os itens da categoria (`itemIds` com todos) |
| PATCH | `/parking-lots/{id}/menu/items/{itemId}/availability` · `/featured` | Bearer | Alterna esgotado / destaque do item |
| POST/DELETE | `/parking-lots/{id}/menu/items/{itemId}/photo` | Bearer | Foto do item (multipart, campo `file`; JPEG/PNG/WebP até 5 MB) |
| GET | `/parking-lots/{id}/cameras` | Bearer | Câmeras do local do dono (públicas e privadas, ordenadas) — seção **Câmeras** |
| POST | `/parking-lots/{id}/cameras` | Bearer | Cadastra câmera (máx. 4/local; URL HTTPS HLS/snapshot; pública exige aceite) |
| PUT/DELETE | `/parking-lots/{id}/cameras/{cameraId}` | Bearer | Edita / exclui câmera (excluir renumera) |
| PUT | `/parking-lots/{id}/cameras/order` | Bearer | Reordena as câmeras (`cameraIds` com todas) |
| GET/POST | `/parking-lots/{id}/coupons` | Bearer | Campanhas de cupom do local com contadores / cria (máx. 20/local) — seção **Cupons** |
| PUT/DELETE | `/parking-lots/{id}/coupons/{campaignId}` | Bearer | Edita / exclui a campanha (cupons pegos caem em cascata) |
| PATCH | `/parking-lots/{id}/coupons/{campaignId}/active` | Bearer | Pausa/reativa a campanha (`{ "isActive": bool }`) |
| POST | `/parking-lots/{id}/coupons/validate` | Bearer | Valida/resgata código no balcão (200 com `status` + mensagem) |
| GET/POST | `/parking-lots/{id}/events` | Bearer | Agenda de eventos do local (qualquer tipo; ativos primeiro) / cria (máx. 30/local) — seção **Agenda de eventos e happy hour** |
| PUT/DELETE | `/parking-lots/{id}/events/{eventId}` | Bearer | Edita (reativar avisa quem favoritou) / exclui o evento |
| POST/DELETE | `/parking-lots/{id}/events/{eventId}/image` | Bearer | Banner do evento (multipart `file`, JPEG/PNG/WebP até 5 MB, mesma validação da galeria; Plus ou acima, como a agenda) / remove (sempre permitido, idempotente). `imageUrl` no evento do dono, na ocorrência pública e no `todayEvent` |
| WS | `/hubs/realtime` | Bearer (via `accessTokenFactory`) | Hub SignalR de tempo real: `notificationCreated`, `reservationChanged`, `pointsChanged` só para a própria conta — seção **Tempo real (SignalR)** |
| GET | `/` | — | Health check simples |

### Busca pública — parâmetros (todos opcionais)

| Parâmetro | Exemplo | Comportamento |
|---|---|---|
| `type` | `type=beachKiosk` ou `type=bar,pizzeria,cafe,iceCreamShop` | Tipo do local: `parking`, `beachKiosk`, `bar`, `pizzeria`, `cafe`, `beautyStudio` ou `iceCreamShop`. Aceita **um tipo ou lista separada por vírgula com lógica OU** entre tipos (a lista do exemplo é a aba "Comer e beber" do front). Omitido, vazio ou `all` (sozinho) = todos os tipos. Item inválido ou vazio na lista retorna 400; duplicados são deduplicados e espaços nas pontas de cada item são tolerados. |
| `search` | `search=gonzaga` | Casa nome, endereço, bairro, **descrição e etiquetas**, sem diferenciar maiúsculas nem acentos (`sao` acha "São"; `musica` acha a etiqueta "música ao vivo"). |
| `neighborhood` | `neighborhood=Centro` | Filtra pelo bairro (também sem acento/caixa). |
| `latitude` + `longitude` | `latitude=-23.9608&longitude=-46.3336` | Devem vir juntas. Preenche `distanceKm` e ordena do mais perto para o mais longe. |
| `radiusKm` | `radiusKm=2` | Exige coordenadas; maior que 0 e no máximo 100. Filtra pela distância. |
| `onlyAvailable` | `onlyAvailable=true` | Só **estacionamentos** com vagas livres > 0 (os demais tipos não têm vagas e ficam fora). |
| `onlyOpenNow` | `onlyOpenNow=true` | Só abertos agora pelo horário cadastrado (America/Sao_Paulo). Sem horário cadastrado fica fora. |
| `onlyWithCoupon` | `onlyWithCoupon=true` | Só locais com cupom pegável agora (campanha ativa, na janela e não esgotada — seção **Cupons**). |
| `onlyHappeningToday` | `onlyHappeningToday=true` | Só locais com evento da agenda **hoje** (America/Sao_Paulo; inclui o de ontem ainda rolando por virada de madrugada). Combinável com os demais filtros — seção **Agenda de eventos e happy hour**. |
| `amenities` | `amenities=wifi,pix` | Comodidades exigidas, separadas por vírgula, lógica **E** (precisa ter todas). Códigos: `covered`, `cameras`, `valet`, `motorcycles`, `evCharging`, `accessible`, `pix`, `creditCard`, `beachService`, `showers`, `wifi`, `liveMusic`, `outdoorArea`, `petFriendly`, `kidsArea`, `tvSports`, `delivery`, `allYouCanEat`, `woodFiredOven`, `remoteWork`, `onlineBooking`, `onSiteParking`, `selfService`, `acai`. Código desconhecido retorna 400. |
| `sort` | `sort=priceAsc` | Ordenação: `distance`, `priceAsc`, `priceDesc`, `name` ou `rating` (melhor avaliados). Preço = **primeira hora** no estacionamento e **faixa `priceLevel`** nos demais tipos (sem faixa por último nos dois sentidos); na busca de todos os tipos, agrupa estacionamentos → quiosques → bares → pizzarias → cafés → estúdios de beleza → sorveterias e ordena pelo preço dentro do grupo (preço/hora e faixa não são comparáveis). Omitido mantém o padrão (distância com coordenadas, nome sem). Valor inválido retorna 400. |

Sem coordenadas e sem `sort`, a lista vem ordenada por nome e `distanceKm` vem `null`. Cada item traz
id, `type`, nome, endereço, bairro, `postalCode` (CEP normalizado
`"00000-000"` ou `null` — seção **CEP do local**), latitude/longitude, telefone, WhatsApp, horário, foto,
`description`, `priceLevel`, `liveStatus`, `liveStatusUpdatedAt`, `tags`,
tabela de preços, disponibilidade (total/livres/atualizado em), `weeklyHours`
(horário estruturado, segunda a domingo), `isOpenNow` (`true`/`false`/`null` sem
horário), `openingStatusLabel` (ex.: "Aberto agora · fecha às 22:00"),
`todayHoursLabel`, `amenities` (códigos das comodidades), `photoUrl` (capa),
`photos` (galeria ordenada, `id` + `url` + `sortOrder`), `photoCount`,
`averageRating`/`reviewCount`, `hasMenu`/`menuItemCount`,
`hasLiveCamera`/`liveCameraCount`, `cameras` (só as públicas),
`hasCoupon`/`couponCount` (campanhas de cupom pegáveis agora),
`hasEvents`/`eventCount`/`todayEvent` (agenda de eventos — seção
**Agenda de eventos e happy hour**) e
`distanceKm` — sem `OwnerId`. O detalhe
`GET /public/parking-lots/{id}` aceita `latitude`+`longitude` opcionais para
preencher `distanceKm`, e retorna 404 para id inexistente ou inativo.
Favoritos (`by-ids`), avaliações, métricas, galeria e "aberto agora" valem
igual para todos os tipos.

Erros de negócio e de parâmetro retornam JSON simples: `{ "error": "mensagem" }`
(400 regra/validação, 401 credenciais, 404 não encontrado, 409 conflito). Ex.: só
`latitude` sem `longitude`, ou `radiusKm` sem coordenadas, retorna 400 explicando.
Erro de validação de campo de formulário retorna o formato padrão do ASP.NET Core.

## Tipos de local (multi-tipo)

O Maré cadastra sete tipos de local na **mesma base** — busca/mapa,
galeria, avaliações, métricas, favoritos e horário/"aberto agora" são os
mesmos; muda o que faz sentido para cada tipo. O campo é `type`:
`"parking"` (estacionamento), `"beachKiosk"` (quiosque de praia), `"bar"`,
`"pizzeria"` (pizzaria), `"cafe"` (café), `"beautyStudio"` (estúdio de
beleza) ou `"iceCreamShop"` (sorveteria). Pizzaria, café, estúdio e
sorveteria se comportam como bar/quiosque:
`description`, `priceLevel`, `liveStatus`, `tags`, cardápio (no estúdio,
lista de serviços na mesma estrutura), agenda, cupons/pontos e reserva
(mesa; no estúdio, horário — mesma mecânica, capacidade por local), sem
vagas nem preço por hora. A **Noite completa** aceita todos eles como
destino; **clima/mar** continua só no quiosque (`404` nos demais).
**Decisão de compatibilidade:** rotas (`/parking-lots`,
`/public/parking-lots`), tabela (`ParkingLots`) e entidade (`ParkingLot`)
mantêm os nomes históricos para todos os tipos — renomear quebraria o front,
as migrations e os favoritos já salvos nos aparelhos sem ganho para o
usuário. Quem distingue é o `type`, presente no DTO público e no do dono.

| | `parking` | demais tipos |
|---|---|---|
| Preço | `priceTable` (primeira hora, adicional, diária, mensalidade) — **obrigatória** | `priceLevel`: faixa de 1 (mais barato) a 4 (mais caro), ou `null` |
| Lotação | Vagas (`totalSpots`/`availableSpots` + `PATCH .../availability`) | Movimento ao vivo `liveStatus`: `"unknown"`, `"quiet"`, `"moderate"`, `"busy"` + `PATCH .../live-status` |
| Na resposta | `priceLevel: null`, `liveStatus: "unknown"`, `liveStatusUpdatedAt: null` | `priceTable`/`availability` zeradas (ignore pelo `type`) |

Regras do contrato (criação e edição):

- **Tipo imutável**: na criação, `type` omitido/null assume `"parking"`;
  na edição, omitido ou igual ao salvo é ok, **diferente retorna 400**
  (para mudar de tipo, exclua e cadastre de novo). Tipo inválido é 400.
- **Campos novos** (todos os tipos): `description` (texto livre, até 600
  caracteres), `priceLevel` (1–4), `liveStatus` e `tags` (etiquetas livres:
  máx. 8, cada uma de 2 a 30 caracteres após aparar, duplicatas sem
  diferenciar caixa/acentos removidas mantendo a primeira grafia).
  `liveStatusUpdatedAt` (ISO 8601 UTC) diz quando o movimento foi
  informado; `null` quando `"unknown"`. Caracteres de controle na
  descrição/etiquetas são recusados (quebra de linha e tabulação na
  descrição são ok). Validação fora da regra retorna **400
  `{ "error": "..." }`** em português.
- **Edição preserva o omitido**: `description`/`priceLevel`/`liveStatus`/
  `tags` omitidos ou `null` não mexem no salvo. Para **limpar**:
  `description: ""`, `tags: []`, `priceLevel: 0`, `liveStatus: "unknown"`
  (limpa também o carimbo). Mudar o movimento pela edição geral também
  atualiza `liveStatusUpdatedAt` (quando o valor muda; repetir o mesmo
  valor mantém o carimbo original). Na criação, os padrões são
  `null`/`null`/`"unknown"`/`[]`.
- **Estacionamento normaliza** `priceLevel`/`liveStatus` válidos para
  `null`/`"unknown"` (valores inválidos continuam sendo 400). Vagas e
  preços funcionam como sempre.
- **Os demais tipos dispensam** `priceTable` e vagas: podem vir omitidas/null
  e, se vierem, são **ignoradas** (os registros internos 1-para-1 nascem
  zerados, sem quebrar as relações). `PATCH .../availability` num
  local que não é estacionamento retorna **400** apontando o movimento ao vivo.
- **`PATCH /parking-lots/{id}/live-status`** com
  `{ "liveStatus": "busy" }`: só o dono (outro dono = 404), só
  demais tipos (estacionamento = 400), atualiza o carimbo em UTC e devolve
  o local atualizado no DTO da área do dono.
- **Comodidades por tipo** (validadas no servidor; código de outro tipo é
  400 nomeando o código): `parking` = `covered`, `cameras`, `valet`,
  `motorcycles`, `evCharging`, `accessible`, `pix`, `creditCard`;
  `beachKiosk` = `beachService`, `showers`, `wifi`, `liveMusic`,
  `outdoorArea`, `petFriendly`, `kidsArea`, `accessible`, `pix`,
  `creditCard`; `bar` = `wifi`, `liveMusic`, `outdoorArea`, `petFriendly`,
  `kidsArea`, `tvSports`, `accessible`, `pix`, `creditCard`; `pizzeria` =
  `delivery`, `allYouCanEat`, `woodFiredOven`, `wifi`, `outdoorArea`,
  `petFriendly`, `kidsArea`, `accessible`, `pix`, `creditCard`; `cafe` =
  `wifi`, `remoteWork`, `petFriendly`, `outdoorArea`, `kidsArea`,
  `accessible`, `pix`, `creditCard`; `beautyStudio` = `onlineBooking`,
  `onSiteParking`, `accessible`, `wifi`, `pix`, `creditCard`;
  `iceCreamShop` = `selfService`, `acai`, `delivery`, `outdoorArea`,
  `petFriendly`, `kidsArea`, `accessible`, `wifi`, `pix`, `creditCard`.
  O filtro público `amenities` continua com lógica **E**.
- **Busca**: `type` filtra um tipo ou uma lista separada por vírgula com
  lógica **OU** entre tipos (ex.: `type=bar,pizzeria,cafe,iceCreamShop`,
  a aba "Comer e beber" do front; item inválido/vazio é 400, duplicados
  deduplicados; omitido/vazio/`all` sozinho = todos); `onlyAvailable`
  só devolve estacionamento com vagas; `sort=priceAsc/priceDesc` ordena
  estacionamento pela primeira hora e os demais tipos pela faixa (sem faixa
  por último), agrupando por tipo na busca de todos (ver tabela de
  parâmetros); o texto da busca casa também `description` e `tags`.

O **cardápio** (categorias e itens com preço; no estúdio, serviços) chegou na
etapa seguinte — ver a seção **Cardápio de quiosques e bares** logo
abaixo. Câmera ao vivo e **reserva de mesa/vaga** também já chegaram —
ver as seções **Câmeras dos locais** e **Reserva de mesa e vaga**.
Movimento ao vivo é **manual** (o dono informa), sem sensor nem contagem
automática; se o dono não atualizar, o `liveStatusUpdatedAt` mostra há
quanto tempo aquilo foi informado.

## CEP do local

Todo local (estacionamento, quiosque ou bar) pode ter **CEP**: campo
`postalCode` no cadastro/edição (`POST`/`PUT /parking-lots`) e nas
respostas do dono e pública (busca, detalhe e favoritos) — `null` =
não informado.

- **Formato**: aceita com ou sem hífen (`"11010-010"` ou `"11010010"`,
  espaços nas pontas são tolerados). A API remove os não-dígitos, exige
  **exatamente 8 dígitos** e grava/devolve sempre normalizado
  `"00000-000"`.
- **Validação**: informado com outro número de dígitos (7, 9, texto sem
  dígito etc.) retorna **400 `{ "error": "..." }`** em português, sem
  gravar nada. A validação é no serviço (sem anotação de tamanho no
  DTO), para a mensagem ser sempre nesse formato.
- **Limpar**: `postalCode` é campo escalar do formulário completo —
  diferente de `description`/`tags`/`priceLevel`/`liveStatus`, na
  edição **omitido/`null`/vazio limpa** o CEP salvo. Na criação,
  omitido/`null`/vazio nasce sem CEP.
- **Busca pública**: o CEP só é exposto no DTO; não há filtro por CEP
  (a busca por texto/bairro e a distância continuam como estavam).
- **Seed**: os locais de exemplo nascem sem CEP, de propósito —
  endereço fictício não ganha CEP inventado, que poderia ser de um
  endereço real de outra pessoa.

## Cardápio de quiosques e bares

Quiosque de praia e bar têm **cardápio**: categorias ordenadas (ex.:
Porções, Pratos, Lanches, Bebidas, Drinks, Sobremesas) com itens
ordenados dentro de cada uma. Estacionamento **não** tem cardápio: na
área do dono as rotas retornam **400** explicando; no público,
**404** (como local inexistente/inativo). Local de outro dono é 404 e
sem login nas rotas do dono é 401, como no resto da API. Erros sempre
`{ "error": "..." }` em português.

A forma é a mesma no dono e no público (`MenuDto`), sempre ordenada por
`sortOrder` (0, 1, 2..., sem buracos):

```json
{
  "parkingLotId": "...",
  "categories": [
    { "id": "...", "name": "Porções", "sortOrder": 0,
      "items": [
        { "id": "...", "categoryId": "...", "name": "Porção de camarão",
          "description": "Serve 2 pessoas.", "price": 89.90,
          "isAvailable": true, "isFeatured": true, "sortOrder": 0,
          "photoUrl": "/uploads/parking-lots/<id>/<arquivo>.jpg" }
      ] }
  ]
}
```

Quiosque/bar sem cardápio montado devolve `categories: []` (não é
erro). Os DTOs de busca pública, detalhe, by-ids e área do dono
(lista/detalhe) trazem **`hasMenu`** e **`menuItemCount`** para o front
decidir se mostra o botão do cardápio: `hasMenu` é
`menuItemCount > 0` (categoria vazia sem nenhum item não conta;
estacionamento é sempre `false`/`0`).

| Método e rota | Quem | O que faz |
|---|---|---|
| `GET /parking-lots/{id}/menu` | dono | Cardápio completo |
| `POST /parking-lots/{id}/menu/categories` `{ "name": "Porções" }` | dono | Cria categoria no fim → 201 (com `items: []`) |
| `PUT /parking-lots/{id}/menu/categories/{categoryId}` `{ "name": "..." }` | dono | Renomeia a categoria |
| `DELETE /parking-lots/{id}/menu/categories/{categoryId}` | dono | Exclui categoria **e itens em cascata**, apagando os arquivos de foto dos itens → 204 |
| `PUT /parking-lots/{id}/menu/categories/order` `{ "categoryIds": [...] }` | dono | Reordena: ids de **todas** as categorias, sem repetir → cardápio inteiro |
| `POST /parking-lots/{id}/menu/categories/{categoryId}/items` | dono | Cria item no fim da categoria → 201 |
| `PUT /parking-lots/{id}/menu/items/{itemId}` | dono | Edita o item; `categoryId` de outra categoria **move** o item |
| `DELETE /parking-lots/{id}/menu/items/{itemId}` | dono | Exclui o item e apaga o arquivo da foto → 204 |
| `PUT /parking-lots/{id}/menu/categories/{categoryId}/items/order` `{ "itemIds": [...] }` | dono | Reordena os itens da categoria (todos, sem repetir) → cardápio inteiro |
| `PATCH /parking-lots/{id}/menu/items/{itemId}/availability` `{ "isAvailable": false }` | dono | Marca esgotado / volta a vender |
| `PATCH /parking-lots/{id}/menu/items/{itemId}/featured` `{ "isFeatured": true }` | dono | Alterna o destaque |
| `POST /parking-lots/{id}/menu/items/{itemId}/photo` (multipart, campo `file`) | dono | Envia/substitui a foto do item → item atualizado |
| `DELETE /parking-lots/{id}/menu/items/{itemId}/photo` | dono | Remove a foto (registro e arquivo); sem foto, é no-op |
| `GET /public/parking-lots/{id}/menu` | público | Cardápio sem login (404 se estacionamento/inativo/inexistente) |

Regras do contrato:

- **Preço 0 = "consultar"** (preço variável, ex.: peixe do dia por
  peso): o front mostra "consultar" em vez de R$ 0,00. Preço válido:
  de 0 a 9999.99, com no máximo 2 casas decimais. `price` é obrigatório
  ao criar/editar item.
- **Validações**: nome de categoria e de item de 2 a 80 caracteres
  (aparado; caracteres de controle são recusados); descrição do item
  opcional até 300 caracteres (vazia vira `null`); **tetos de 20
  categorias e 200 itens por local**. Fora da regra é 400 em português.
- **Criar entra no fim** da lista (categoria no fim do cardápio, item
  no fim da categoria); **excluir renumera** o restante sem buracos;
  **reordenar exige exatamente os ids existentes** — faltando,
  repetido ou de outro local/categoria é 400.
- **Mover de categoria** é pelo `PUT` do item com outro `categoryId`
  (do mesmo local; categoria inexistente/de outro local é 404): sem
  `sortOrder`, o item vai para o **fim** da nova categoria; com
  `sortOrder`, entra naquela posição (0 = primeiro, empurrando os
  seguintes; acima do fim é preso ao fim). `sortOrder` no `PUT` também
  reposiciona dentro da mesma categoria. `categoryId` omitido mantém a
  categoria atual.
- **Defaults do item**: `isAvailable` omitido assume `true`,
  `isFeatured` omitido assume `false` (criação e edição — para
  alternar só um dos dois, use os PATCH). Item esgotado
  (`isAvailable: false`) **continua visível** no cardápio público.
- **Foto do item** usa o mesmo caminho da galeria: JPEG/PNG/WebP até
  5 MB conferidos por magic bytes, arquivo em
  `wwwroot/uploads/parking-lots/{id}/` servido pela API (`photoUrl`
  relativo). Trocar a foto apaga a antiga; excluir item ou categoria
  apaga os arquivos. Preserve a pasta de uploads ao trocar o zip, como
  as fotos da galeria (passo 0).
- **Métrica**: abrir o cardápio registra o evento `menuView` (ver
  **Métricas do painel do dono**) e aparece no painel como
  `menuViews` nos totais, na série diária e na variação.

Exemplo rápido (com o token do dono e o id de um quiosque/bar):

```bash
curl -X POST http://localhost:5096/parking-lots/<id>/menu/categories \
  -H "Authorization: Bearer <token>" -H "Content-Type: application/json" \
  -d '{ "name": "Porções" }'
curl -X POST http://localhost:5096/parking-lots/<id>/menu/categories/<categoryId>/items \
  -H "Authorization: Bearer <token>" -H "Content-Type: application/json" \
  -d '{ "name": "Porção de camarão", "description": "Serve 2", "price": 89.90, "isFeatured": true }'
curl http://localhost:5096/public/parking-lots/<id>/menu
```

## Câmeras dos locais

Qualquer local — estacionamento, quiosque ou bar — pode ter até **4
câmeras**: o dono cadastra a URL HTTPS da transmissão e decide se ela é
**pública** (aparece no detalhe público, para o visitante ver o
movimento antes de ir) ou **privada** (só ele vê, na área do dono — a
URL de câmera privada **nunca** aparece em resposta pública). Local de
outro dono é 404 e sem login nas rotas do dono é 401, como no resto da
API. Erros sempre `{ "error": "..." }` em português.

**O servidor não busca nem faz proxy da URL** — só valida o formato
(não há SSRF aqui). Quem conecta na origem é o **navegador do
visitante**, direto na `streamUrl`. Consequências práticas para o dono:

- A origem precisa servir **HTTPS com CORS liberado**
  (`Access-Control-Allow-Origin`) para o domínio do front, senão o
  navegador bloqueia a reprodução. É o caso típico de um serviço de
  streaming (Mux, Cloudflare Stream etc.) ou de um gateway/reverse
  proxy HTTPS na frente da câmera (ex.: go2rtc/MediaMTX atrás de um
  proxy com certificado).
- **Nunca exponha a porta da câmera direto na internet** (RTSP 554,
  HTTP da câmera, DVR/NVR sem proteção): além de a API recusar
  `rtsp://`/`http://`/endereço interno, câmera exposta é convite para
  invasão e para vazar a rede do local. O caminho seguro é a câmera
  ficar na rede interna e só um serviço HTTPS público publicar a
  transmissão.
- URL com **usuário/senha embutidos** (`https://usuario:senha@...`) é
  recusada: a credencial ficaria visível para qualquer visitante. Se a
  origem usa URL assinada (token na query), tudo bem — mas saiba que
  quem abrir o detalhe público enxerga a URL inteira.

| Método e rota | Quem | O que faz |
|---|---|---|
| `GET /parking-lots/{id}/cameras` | dono | Câmeras do local (públicas e privadas), ordenadas por `sortOrder` |
| `POST /parking-lots/{id}/cameras` | dono | Cadastra no fim da lista → 201 (máx. 4 por local) |
| `PUT /parking-lots/{id}/cameras/{cameraId}` | dono | Edita (substitui os campos) |
| `DELETE /parking-lots/{id}/cameras/{cameraId}` | dono | Exclui e renumera as restantes → 204 |
| `PUT /parking-lots/{id}/cameras/order` `{ "cameraIds": [...] }` | dono | Reordena: ids de **todas** as câmeras, sem repetir → lista reordenada |

Corpo de criação/edição e resposta do dono:

```json
{ "name": "Entrada", "streamUrl": "https://cameras.exemplo.com.br/entrada.m3u8",
  "kind": "hls", "isPublic": true, "consentAccepted": true }
```
```json
{ "id": "...", "name": "Entrada",
  "streamUrl": "https://cameras.exemplo.com.br/entrada.m3u8",
  "kind": "hls", "isPublic": true, "sortOrder": 0,
  "consentAcceptedAt": "2026-12-24T20:00:00Z",
  "createdAt": "2026-12-24T20:00:00Z", "updatedAt": "2026-12-24T20:00:00Z" }
```

Regras do contrato:

- **Formatos (v1)**: `kind: "hls"` = vídeo ao vivo, playlist `.m3u8`;
  `kind: "snapshot"` = imagem parada (`.jpg`/`.jpeg`/`.png`/`.webp`)
  que o front recarrega de tempos em tempos. `kind` é **opcional**: a
  extensão da URL decide (a query de URL assinada não conta); sem
  extensão conhecida, `kind` é obrigatório; `kind` divergente da
  extensão conhecida é 400. MJPEG, WebRTC e RTSP direto ficam fora da
  v1.
- **Validação forte da URL** (400 nomeando o problema): só `https://`;
  sem usuário/senha embutidos; sem fragmento (`#...`); até 2048
  caracteres; recusados `localhost`, `*.local`, nome interno sem
  domínio e IP literal privado/reservado/loopback/link-local/CGNAT/
  documentação/multicast (v4 e v6, inclusive formas ofuscadas como
  `0x7f000001` ou `127.1`, que o navegador resolveria como loopback).
  IP público literal no formato comum é aceito, mas o recomendado é
  domínio (certificado HTTPS para IP é raro).
- **Nome** de 2 a 80 caracteres (aparado). **Teto de 4 câmeras** por
  local, qualquer tipo. Criar entra no fim; excluir renumera sem
  buracos; reordenar exige exatamente os ids existentes.
- **Consentimento e privacidade**: câmera **pública** exige
  `consentAccepted: true` — ao criar pública, ao tornar uma câmera
  pública e ao trocar a URL de uma câmera pública — e o aceite fica
  carimbado em `consentAcceptedAt` (UTC). Sem aceite, 400 explicando.
  Câmera **privada** pode ser criada sem aceite (`consentAcceptedAt`
  vem `null` até tornar pública); renomear uma pública sem trocar a
  URL não exige aceite novo e preserva o carimbo original. O aceite é
  o dono confirmando que tem o direito de transmitir aquelas imagens e
  que elas não expõem a privacidade de ninguém (pessoas identificáveis,
  placa de carro de cliente, área interna sensível etc. são
  responsabilidade de quem publica — na dúvida, deixe privada).
- **Defaults**: `isPublic` omitido assume `false` (privada);
  `consentAccepted` omitido assume `false`.
- **DTOs**: busca pública, detalhe público, by-ids e área do dono
  (lista/detalhe) trazem **`hasLiveCamera`** e **`liveCameraCount`**
  (só câmeras públicas contam: `hasLiveCamera` é
  `liveCameraCount > 0` — é o sinal para o botão "Ao vivo"). O DTO
  público traz ainda **`cameras`**: `[{ id, name, streamUrl, kind,
  sortOrder }]`, **somente as públicas**, ordenadas. O DTO do dono traz
  `cameras` completa (públicas e privadas, no formato da resposta
  acima).
- **Métrica**: assistir à câmera pública registra o evento
  `cameraView` (ver **Métricas do painel do dono**) e aparece no
  painel como `cameraViews` nos totais, na série diária e na variação.
- **Limites da v1**: sem proxy/transcodificação no servidor (a origem
  precisa entregar HLS/snapshot HTTPS com CORS pronto); sem gravação,
  sem histórico de imagens, sem detecção de câmera fora do ar (o front
  mostra o erro de reprodução); sem senha por câmera (pública é
  pública para quem tiver a URL); teto de 4 por local.

Exemplo rápido (com o token do dono e o id de um local qualquer):

```bash
curl -X POST http://localhost:5096/parking-lots/<id>/cameras \
  -H "Authorization: Bearer <token>" -H "Content-Type: application/json" \
  -d '{ "name": "Entrada", "streamUrl": "https://cameras.exemplo.com.br/entrada.m3u8", "isPublic": true, "consentAccepted": true }'
curl http://localhost:5096/public/parking-lots/<id>   # cameras[] só com as públicas
```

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

Quiosque ou bar usa o mesmo `POST /parking-lots`, com `type`, faixa de preço,
movimento, descrição e etiquetas — sem `priceTable` nem vagas:

```json
{
  "type": "beachKiosk",
  "name": "Quiosque Brisa Serena",
  "address": "Av. Presidente Wilson, s/n - Gonzaga, Santos/SP",
  "neighborhood": "Gonzaga",
  "latitude": -23.9689,
  "longitude": -46.3282,
  "phone": null,
  "whatsApp": "5513999999999",
  "description": "Quiosque pé na areia, com serviço de praia e porções para dividir.",
  "priceLevel": 2,
  "liveStatus": "busy",
  "tags": ["porções", "caipirinha", "pé na areia"],
  "amenities": ["beachService", "showers", "wifi", "pix", "creditCard"]
}
```

Informar o movimento depois (botão rápido do dono):
`PATCH /parking-lots/<ID>/live-status` com `{ "liveStatus": "moderate" }`
(devolve o local atualizado, com `liveStatusUpdatedAt` carimbado).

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
local fica fora desse filtro. Vale igual para os três tipos.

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

Cada local pode oferecer comodidades de uma **lista fechada** de 24 itens,
gravadas como enum de flags (`Amenities`) numa coluna `int` de
`ParkingLots` (migration `AddAmenities`; as de quiosque/bar, as de
pizzaria/café/estúdio e as de sorveteria entraram como bits novos no fim
do enum, sem migration de coluna e sem renumerar os existentes) — sem tabela de
junção para uma lista pequena e estável, e o filtro da busca vira um AND de
bits. Na API elas vão e voltam como **códigos**: as históricas do
estacionamento — `covered` (coberto), `cameras` (câmeras), `valet`
(manobrista), `motorcycles` (aceita moto), `evCharging` (carregador de carro
elétrico), `accessible` (acessível), `pix` (aceita Pix) e `creditCard`
(aceita cartão) — e as de quiosque/bar — `beachService` (serviço de praia),
`showers` (chuveiro), `wifi`, `liveMusic` (música ao vivo), `outdoorArea`
(área externa), `petFriendly`, `kidsArea` (espaço kids) e `tvSports` (TV
com esporte) — e as de pizzaria/café/estúdio — `delivery` (entrega),
`allYouCanEat` (rodízio), `woodFiredOven` (forno a lenha), `remoteWork`
(trabalho remoto), `onlineBooking` (agendamento online) e
`onSiteParking` (estacionamento no local) — e as de sorveteria —
`selfService` (self-service por peso) e `acai` (açaí). `wifi`,
`petFriendly` e
`accessible` são reusados onde o significado é o mesmo. Os rótulos em
português são responsabilidade do front.

**Cada tipo tem seu conjunto válido** (ver a tabela na seção **Tipos de
local**): `accessible`, `pix` e `creditCard` valem para todos; o resto é
do tipo. Código conhecido mas de outro tipo (ex.: `covered` num bar,
`wifi` num estacionamento) retorna 400 nomeando o código e listando os
válidos para aquele tipo — a validação é do servidor, não só do front.

No payload de criação/edição, `amenities` é lista de códigos: **omitido/null**
na edição não mexe no conjunto salvo (na criação, nasce sem nenhuma); **lista
vazia** limpa todas; **lista preenchida** substitui o conjunto. Código
desconhecido retorna 400 `{ "error": "..." }` nomeando o código e listando os
válidos. As respostas do dono e as públicas trazem `amenities` (lista de
códigos, vazia quando nenhuma).

Na busca pública, `amenities=wifi,pix` filtra com lógica **E** (precisa ter
todas as pedidas) e combina com os demais filtros; `sort` ordena por
`distance`, `priceAsc`, `priceDesc` (preço por tipo — ver parâmetros da
busca), `name` ou `rating`.

## Galeria de fotos

Cada local (qualquer tipo) tem uma **galeria de até 8 fotos** ordenadas; a
**primeira é a capa**, que aparece nos cards da busca e do dono. O
`photoUrl` dos DTOs (dono e público) é mantido sincronizado com a capa, e
os DTOs também trazem `photos[]` (ordenadas, com `id`, `url` e
`sortOrder`) e `photoCount`.

```bash
# Adicionar fotos (uma ou várias de uma vez)
curl -X POST "http://localhost:5096/parking-lots/<ID>/photos" \
  -H "Authorization: Bearer <token>" \
  -F "files=@entrada.jpg" -F "files=@vagas.jpg"

# Reordenar (a primeira vira a capa — é assim que se define a capa)
curl -X PUT "http://localhost:5096/parking-lots/<ID>/photos/order" \
  -H "Authorization: Bearer <token>" -H "Content-Type: application/json" \
  -d '{ "photoIds": ["<id-da-nova-capa>", "<id-2>", "<id-3>"] }'

# Remover uma foto
curl -X DELETE "http://localhost:5096/parking-lots/<ID>/photos/<PHOTO_ID>" \
  -H "Authorization: Bearer <token>"
```

- Formatos aceitos: **JPEG, PNG ou WebP**, até **5 MB cada**. A API confere
  extensão, content-type e a assinatura do arquivo (magic bytes); formato
  ou tamanho inválido retorna 400 `{ "error": "..." }`. O upload de várias
  fotos é tudo-ou-nada: valida todas antes de gravar qualquer arquivo.
  Passar do teto de 8 também é 400, dizendo quantas já existem. Só o dono
  mexe na galeria (outro dono: 404; foto de outro lote na ordem: 400).
- No storage **Local** (padrão), os arquivos ficam em
  `src/Parking.Api/wwwroot/uploads/parking-lots/<ID>/<guid>.jpg`
  (pasta criada automaticamente, fora do Git e do zip) e são servidos pela
  própria API. As URLs salvas e retornadas são **caminhos relativos**
  `/uploads/parking-lots/<ID>/<guid>.jpg` — o front monta a URL absoluta a
  partir da base da API. No storage **S3**, a foto vai para o bucket e a
  URL já nasce absoluta (ver **Storage de fotos** abaixo). Remover apaga
  registro e arquivo/objeto e renumera a ordem; apagar a capa faz a
  próxima assumir. Editar o local (PUT) **não** mexe nas fotos.
- **Compatibilidade**: quem já tinha foto de capa antes da galeria não
  perde nada — a migration `AddParkingLotPhotos` incorpora a capa atual
  como primeira foto (o arquivo não se move). Os endpoints antigos
  `POST`/`DELETE /parking-lots/{id}/photo` continuam funcionando como
  atalho da capa (trocar/remover só a primeira, mantendo o resto).
- Em produção com volume (VPS/Oracle), as fotos ficam no volume `uploads`
  do pacote de deploy. Em hospedagem sem disco persistente (Render free),
  ligue o storage S3 — próxima seção.

## Storage de fotos: Local ou S3 (Cloudflare R2)

Onde as fotos (galeria do local, foto de item do cardápio **e** foto
de perfil do usuário, mesmo storage) são guardadas é configuração,
seção `Storage`:

| `Storage:Provider` | Onde fica | URL salva/retornada |
|---|---|---|
| `Local` (padrão) | Disco, `wwwroot/uploads/parking-lots/<ID>/<guid>.ext` (local/cardápio) e `wwwroot/uploads/avatars/<userId>/<guid>.ext` (perfil), servidas pela API | Relativa: `/uploads/parking-lots/<ID>/<guid>.ext` / `/uploads/avatars/<userId>/<guid>.ext` |
| `S3` | Bucket compatível com S3 (Cloudflare R2 no combo gratuito; MinIO/AWS S3 também), chave `parking-lots/<ID>/<guid>.ext` / `avatars/<userId>/<guid>.ext` | Absoluta: `{PublicBaseUrl}/parking-lots/<ID>/<guid>.ext` / `{PublicBaseUrl}/avatars/<userId>/<guid>.ext` |

Desenvolvimento e deploy com volume não mudam nada: sem configurar,
é `Local`. Para o S3, as chaves (em produção, só variáveis de
ambiente — nunca no Git):

```bash
Storage__Provider=S3
Storage__S3__Bucket=mare-fotos
Storage__S3__Endpoint=https://<account-id>.r2.cloudflarestorage.com
Storage__S3__AccessKey=<access key do token R2>
Storage__S3__SecretKey=<secret key do token R2>
Storage__S3__PublicBaseUrl=https://pub-<id>.r2.dev   # ou domínio customizado, sem barra no fim
Storage__S3__Region=auto                            # no R2 é sempre "auto" (padrão)
```

- **Validação na subida**: `Provider=S3` sem algum campo obrigatório
  (ou provider/URL inválido) faz a API recusar a subida com mensagem
  em português nomeando a variável que falta, sem vazar valor nenhum.
  O `/health` mostra o modo em uso (`"storage":"Local"|"S3"`).
- **Implementação**: assinatura AWS Signature V4 própria com
  `HttpClient` (só PUT/DELETE path-style), sem pacote novo — o SDK da
  AWS seria peso para duas operações. O objeto sobe com content-type
  certo e `Cache-Control: public, max-age=31536000, immutable` (nome
  GUID = conteúdo que nunca muda). Testado contra MinIO de verdade
  (que confere a assinatura como o R2).
- **Exclusão** é best-effort nos dois modos: remover foto/item/local/
  conta apaga o objeto; URL que não é do modo atual (ex.: `/uploads/...`
  antiga com o storage em S3) é ignorada e continua servida pela API
  enquanto o arquivo existir. Foto antiga **não migra sozinha** para o
  bucket — reenviar pelo painel ou copiar manualmente.
- **Seed** continua só em Development; com `Provider=S3` ele funciona
  igual e as fotos de exemplo sobem para o bucket configurado (o
  comando avisa). Sem migration nova: storage é só configuração, a
  coluna de URL já comporta a URL absoluta.
- Passo a passo do combo gratuito (Render + Neon + R2 + Pages):
  `parking-deploy/PUBLICAR-GRATIS.md`.

## Seed de locais de exemplo

Para ver busca, mapa, galeria e "aberto agora" com volume, há um seed de
demonstração com **36 locais fictícios — 12 estacionamentos, 6 quiosques de
praia, 6 bares, 2 pizzarias, 2 cafés, 2 estúdios de beleza,
2 sorveterias, 2 padarias e 2 perfumarias** (nomes
inventados, sem marcas reais; os endereços de
exemplo ficam em bairros de Santos — Gonzaga, Boqueirão, Centro, Vila
Mathias, Encruzilhada, Ponta da Praia, Aparecida, Embaré, José Menino e
Campo Grande — mas é só dado de demonstração, o sistema é para várias
cidades). Estacionamentos com preços, vagas e horários variados (comercial,
24 horas, virada de madrugada, fechado no domingo, um sem horário
informado, alguns lotados); quiosques na orla (Gonzaga, Boqueirão, Embaré,
Aparecida, Ponta da Praia e José Menino) e bares em bairros variados, com
descrição, etiquetas, faixa de preço, movimento ao vivo, horários e
comodidades do tipo variados. Nomes e números são inventados e
telefone/WhatsApp vêm vazios.

É comando explícito, **nunca automático** na subida normal, e só roda em
Development (fora dele, recusa com mensagem e exit code 1). Com a API parada,
na raiz do backend:

```powershell
dotnet run --project src\Parking.Api --launch-profile http -- --seed
```

Ele popula o banco, imprime o resumo (criados × já existiam **por tipo** ×
comodidades preenchidas) e encerra sem subir o servidor. É **idempotente**:
rodar de novo não duplica nada — o usuário demo é localizado pelo e-mail e
cada local por **tipo + nome + bairro** — e **não sobrescreve** edições que
você tenha feito nos exemplos (vagas, fotos, horários, comodidades,
descrição); apenas completa o que estiver faltando. **Quem rodou o seed
antigo** (sem os tipos mais recentes, já com fotos/avaliações/métricas) ganha
**só os locais novos completos** ao rodar de novo: as guardas de fotos,
avaliações e histórico são **por lote** — lote antigo que já tem qualquer
foto/avaliação/evento fica intocado (o histórico dele não é regenerado) e
só lote sem nada daquilo recebe o conteúdo fictício; a segunda execução não
cria nada novo. Os exemplos já nascem com comodidades variadas; rodar de
novo **preenche as comodidades** dos exemplos que estiverem sem nenhuma,
sem tocar nos que já tiverem alguma. O **histórico fictício de métricas**
dos últimos 30 dias (funil coerente, incluindo aberturas de cardápio
`menuView` nos locais com cardápio/serviços e `cameraView` onde há câmera
pública; fins de semana mais fortes na praia, nos quiosques, bares e
pizzarias e sorveterias), os **cardápios fictícios** dos 6 quiosques,
6 bares, 2 pizzarias, 2 cafés, 2 sorveterias e 2 padarias, as **listas de
serviços** dos 2 estúdios e os **catálogos** das 2 perfumarias (estoque finito variado, um esgotado e um "consultar" em cada)
(categorias típicas do perfil de cada um, 9–17 itens por local com
nomes, descrições e preços plausíveis, 2–3 destaques, um esgotado em
alguns, preço "consultar" onde faz sentido e fotos abstratas no tema
em parte dos itens; 20 cardápios/serviços e 269 itens no total, só onde ainda
não houver categoria nenhuma), as **avaliações fictícias** dos últimos 60 dias
(nomes e comentários em português do tipo do local, notas coerentes com o
perfil de cada lote, algumas com resposta do dono) e a **galeria de fotos
de exemplo** (3–5 imagens abstratas elegantes no tema, geradas localmente e
embutidas no projeto em `src/Parking.Infrastructure/Data/Seed/Assets`,
copiadas para os uploads pelo mesmo caminho do upload real, reaproveitando
os mesmos assets em todos os tipos) seguem esse critério por lote; rodar de
novo não duplica nem apaga dado real registrado nos exemplos. As
**câmeras de demonstração** seguem o mesmo critério: uma câmera pública
"Câmera de demonstração" (stream HLS de teste público da Mux,
`https://test-streams.mux.dev/x36xhzz/x36xhzz.m3u8`, com CORS
liberado — vídeo de exemplo, não é câmera de verdade) no primeiro
estacionamento e no primeiro quiosque de exemplo, **só onde o local
ainda não tiver câmera nenhuma**; rodar de novo não duplica nem toca em
câmera real. Quem já tinha rodado o seed antes (histórico já gerado)
ganha as câmeras de demonstração, mas o histórico antigo não é
regenerado — `cameraView` no histórico só nasce em lote que ainda não
tinha evento nenhum. As **campanhas de cupom de exemplo** seguem o mesmo
critério: uma no primeiro local de cada tipo ("10% na primeira hora",
"Caipirinha em dobro", "Porção grátis acima de R$ 80", "Pizza doce grátis
no rodízio", "Café coado em dobro", "10% na primeira manicure" e
"Segunda bola grátis"), ativas
e válidas por **60 dias a partir da primeira
execução**, **só onde o local ainda não tiver campanha nenhuma**; rodar
de novo não duplica nem renova a validade, e nenhum cupom pego fictício é
gerado (quem testar pega o dele de verdade — seção **Cupons**). A
**agenda de eventos de exemplo** segue o mesmo critério: cada local que
não é estacionamento ganha dois eventos semanais (happy hour, música,
rodízio, brunch, terça da manicure, self-service em dobro...) e um único
com data relativa ao dia do seed (hoje, amanhã ou próximo sábado, girando por
local — base semeada do zero sempre tem "acontecendo hoje"), e o
primeiro estacionamento ganha uma promoção semanal de sábado, **só
onde o local ainda não tiver evento nenhum**; rodar de novo não
duplica, evento único vencido não é renovado (os semanais mantêm a
agenda viva) e nenhum aviso da central é gerado pelo seed — seção
**Agenda de eventos e happy hour**. As **reservas de exemplo** são só
a configuração ligada nos 2 primeiros de cada tipo (capacidades
10/8/6/8/6/4/6), **só onde ainda estiver desligado**;
rodar de novo não muda nada e nenhuma reserva fictícia é criada —
seção **Reserva de mesa e vaga**.

Os exemplos pertencem a um dono demo separado da sua conta:

- **E-mail:** `demo@parking.local`
- **Senha:** `Parking123!`

Entre no front com ele para editar vagas/fotos/horários/movimento dos
exemplos. É conta
de **demonstração local**: apague ou troque a senha antes de qualquer uso real,
e nunca exponha essa senha fora da sua máquina.

Para remover os exemplos: entre como demo e exclua os locais pelo
painel (exclusão lógica), ou, se quiser apagar de vez, rode no SSMS — primeiro
os filhos, depois os locais e o usuário:

```sql
DECLARE @demo uniqueidentifier = (SELECT Id FROM Users WHERE Email = 'demo@parking.local');
DELETE e FROM ParkingLotEvents e JOIN ParkingLots p ON p.Id = e.ParkingLotId WHERE p.OwnerId = @demo;
DELETE r FROM Reviews r JOIN ParkingLots p ON p.Id = r.ParkingLotId WHERE p.OwnerId = @demo;
DELETE f FROM ParkingLotPhotos f JOIN ParkingLots p ON p.Id = f.ParkingLotId WHERE p.OwnerId = @demo;
DELETE i FROM MenuItems i JOIN ParkingLots p ON p.Id = i.ParkingLotId WHERE p.OwnerId = @demo;
DELETE c FROM MenuCategories c JOIN ParkingLots p ON p.Id = c.ParkingLotId WHERE p.OwnerId = @demo;
DELETE cam FROM PlaceCameras cam JOIN ParkingLots p ON p.Id = cam.ParkingLotId WHERE p.OwnerId = @demo;
DELETE pe FROM PlaceEvents pe JOIN ParkingLots p ON p.Id = pe.ParkingLotId WHERE p.OwnerId = @demo;
DELETE cc FROM CouponClaims cc JOIN ParkingLots p ON p.Id = cc.ParkingLotId WHERE p.OwnerId = @demo;
DELETE cp FROM CouponCampaigns cp JOIN ParkingLots p ON p.Id = cp.ParkingLotId WHERE p.OwnerId = @demo;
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

## Métricas do painel do dono

O front registra interações públicas e o dono lê o agregado em
`/metricas`. Eventos medidos: `searchImpression` (apareceu nos resultados
da busca), `detailView` (página pública aberta), `directionsClick`
(Como chegar), `whatsAppClick`, `callClick` (Ligar), `shareClick`
(compartilhar/copiar link), `favoriteClick` (visitante favoritou o
estacionamento — só ao favoritar, não ao desfavoritar; aparece no painel
como o card **Favoritos**), `menuView` (visitante abriu o cardápio do
quiosque/bar), `cameraView` (visitante assistiu à câmera pública do
local) e `eventView` (visitante abriu a agenda de eventos do local).
No painel, `menuView`/`cameraView`/`eventView` aparecem como
`menuViews`/`cameraViews`/`eventViews` nos totais, na série diária e na variação,
como os demais — sem migration nova para isso: o tipo do evento é um
inteiro sem check constraint. Vale para os três tipos de local
(`menuView` só faz sentido em quiosque/bar; `cameraView`, onde houver
câmera pública; `eventView`, onde houver agenda — os três tipos podem
ter). `eventView` é aceito no registro individual e no em lote, como
`menuView`/`cameraView`. Cupons entram igual, mas com uma diferença: `couponClaim`
(cupom pego) e `couponRedeem` (cupom resgatado no balcão) são registrados
**só pelo servidor**, no claim/validação de verdade — o endpoint público
de eventos **recusa** esses tipos com 400, para ninguém inflar o painel
na mão. Aparecem como `couponClaims`/`couponRedeems` nos totais, na série
diária e na variação (seção **Cupons**). Reserva é o mesmo desenho:
`reservationRequest` (pedido de reserva) é registrado **só pelo
servidor**, no pedido de verdade, o endpoint público recusa o tipo e
ele aparece como `reservationRequests` nos totais, na série diária e
na variação (seção **Reserva de mesa e vaga**).

**Privacidade:** nenhum evento guarda IP, user-agent, cookie ou
identificador de visitante — só local, tipo de evento e instante (UTC),
na tabela `ParkingLotEvents` (migration `AddParkingLotEvents` nos dois
providers; scripts `database/AddParkingLotEvents.sql` e
`database/PostgresAddParkingLotEvents.sql`). É métrica de produto, não
auditoria: robôs podem inflar os números. Contenção de abuso: no máximo
300 eventos/minuto por IP (contagem só em memória; o IP nunca é gravado)
e 100 ids por chamada em lote. O front ainda deduplica impressão/detalhe
por sessão (30 min) e não conta o dono logado nos próprios locais.

Endpoints:

| Método e rota | Quem | O que faz |
|---|---|---|
| `POST /public/parking-lots/{id}/events` `{ "type": "detailView" }` | público | Registra um evento; lote inexistente/inativo é ignorado (204), tipo inválido é 400 |
| `POST /public/parking-lots/events/batch` `{ "parkingLotIds": [...], "type": "searchImpression" }` | público | Mesmo evento para vários lotes (impressões); repetidos contam uma vez |
| `GET /parking-lots/{id}/metrics?days=7\|30` | dono | Totais por tipo, série diária (fuso America/Sao_Paulo), conversão e variação vs. período anterior; outro dono recebe 404 |
| `GET /parking-lots/metrics/summary?days=7\|30` | dono | Idem para todos os lotes, com recorte por lote |

Conversão = (como chegar + WhatsApp + ligar) ÷ visualizações do detalhe
(`null` sem visualizações). Variação percentual compara com a janela
equivalente imediatamente anterior (`null` quando o período anterior era
zero e o atual não — "novo no período").

## Favoritos (no aparelho e, com conta, sincronizados)

Visitante favorita **sem login** pelo coração nos cards da busca, no
popup do pino e na página do local (qualquer tipo). Sem conta, os
favoritos ficam no **localStorage do aparelho** (só ids + data), como
sempre. Com conta (opcional), eles sincronizam na tabela
`UserFavorites` (migration `AddVisitorAccount`): `GET /me/favorites`,
`PUT`/`DELETE /me/favorites/{parkingLotId}` idempotentes (local
inexistente 404; **inativo é aceito** — a linha fica e o card volta se
ele reativar) e `POST /me/favorites/merge` funde a lista do aparelho no
login (máx. 200 ids, sem duplicar, inexistente ignorado) — ver seção
**Conta do visitante**. A página `/favoritos` e o filtro "Só favoritos"
da busca montam os cards com:

```
GET /public/parking-lots/by-ids?ids=<id1>,<id2>,...
```

Máximo de **100 ids** por chamada, mesmo DTO público da busca (sem
`OwnerId`), **na ordem pedida**; ids repetidos contam uma vez e
inexistentes ou inativos são **omitidos em silêncio** — é assim que o
front limpa favorito de local desativado/excluído. Id malformado
ou lista acima do teto retorna 400 `{ "error": "..." }`; sem `ids`, 400
também. Favoritar registra o evento `favoriteClick` nas métricas do dono
(ver seção acima); desfavoritar não registra nada.

## Avaliações dos usuários

Visitante avalia **sem login** na página pública do local (qualquer tipo): nota
de 1 a 5 estrelas (obrigatória), nome de exibição (2–40 caracteres,
obrigatório) e comentário opcional (até 500 caracteres). Tabela `Reviews`
(migration `AddReviews` nos dois providers; scripts
`database/AddReviews.sql` e `database/PostgresAddReviews.sql`).

**Uma avaliação por aparelho por local:** o front gera um token
aleatório guardado no aparelho (`localStorage`) e o envia nas escritas; o
servidor grava **só o hash SHA-256** dele (`ReviewerTokenHash`, índice
único com `ParkingLotId`) — nunca o token, nunca IP ou user-agent.
Reenviar com o mesmo token **atualiza** a própria avaliação (marca
editada) em vez de duplicar. Apagar a própria também é com o token
(header `X-Reviewer-Token`).

**Moderação do dono:** ele pode **ocultar/reexibir** e **responder** (até
500 caracteres; resposta vazia limpa), mas **não edita nota/comentário do
visitante nem apaga a avaliação de vez** — quem apaga é o visitante.
Oculta some do público e da média, mas continua existindo (o visitante
ainda pode editar/apagar a dele, e o dono pode reexibir).

**Agregados:** busca pública, detalhe e cards do dono trazem
`averageRating` (média das visíveis, 1 casa; `null` sem nenhuma) e
`reviewCount`, calculados numa consulta agrupada só (sem N+1). A busca
aceita `sort=rating` (melhor avaliados; sem avaliação por último, empate
por nº de avaliações) e `minRating` (média mínima de 1 a 5; sem avaliação
fica fora). Contenção de abuso: no máximo 30 escritas de avaliação por
minuto por IP (contagem só em memória; o IP nunca é gravado) — sem conta
de usuário, é contenção de abuso óbvio, não antifraude; a moderação é a
segunda linha.

**Com conta (opcional):** o `POST` público aceita JWT opcional — logado,
a avaliação vincula na conta (uma por conta por local, de qualquer
aparelho; nome de exibição padrão é o nome da conta e o
`reviewerToken` é dispensável), já tendo uma anônima neste aparelho ela
é vinculada em vez de duplicar, e `POST /me/reviews/merge` funde as do
aparelho no login. `GET /me/reviews` lista as próprias (com nome do
local) e `PATCH`/`DELETE /me/reviews/{id}` editam/apagam só as próprias
(alheia/anônima = 404). O dono continua sem editar nota alheia, e
avaliar o próprio local continua permitido, como sempre foi. Detalhes e
conflitos do merge na seção **Conta do visitante**.

Endpoints:

| Método e rota | Quem | O que faz |
|---|---|---|
| `GET /public/parking-lots/{id}/reviews?page=&pageSize=` | público | Visíveis, recentes primeiro, com média/contagem/distribuição (só visíveis); pageSize 1–50, padrão 10 |
| `POST /public/parking-lots/{id}/reviews` `{ rating, authorName, comment, reviewerToken }` | público | Publica (201) ou atualiza a própria pelo token (200); lote inativo/inexistente 404, validação 400 |
| `GET /public/parking-lots/{id}/reviews/mine` (header `X-Reviewer-Token`) | público | A avaliação deste aparelho; 404 se ainda não avaliou |
| `DELETE /public/parking-lots/{id}/reviews/mine` (header `X-Reviewer-Token`) | público | Apaga a própria avaliação (204) |
| `GET /parking-lots/{id}/reviews?page=&pageSize=` | dono | Todas, incluindo ocultas (`isHidden`, `hiddenCount`); média só das visíveis; outro dono 404 |
| `PATCH /parking-lots/{id}/reviews/{reviewId}` `{ isHidden?, ownerResponse? }` | dono | Ocultar/reexibir e/ou responder (vazio limpa); campo omitido não mexe; outro dono 404 |

## Cupons

O dono de qualquer tipo de local cria **campanhas de cupom** (vantagem +
janela de validade + limite opcional), o visitante **pega um código sem
login** e mostra no balcão, e o dono **valida/resgata** o código na área
dele. Tabelas `CouponCampaigns` e `CouponClaims` (migration `AddCoupons`
nos dois providers; scripts `database/AddCoupons.sql` e
`database/PostgresAddCoupons.sql`).

**O limite é de cupons pegos.** `usageLimit` (1–100000, `null` = sem
limite) é o teto de cupons **pegos** (claims), não de resgates: é o
número que o dono controla ("restam X" = `remainingCount`) e quem pegou
dentro do limite pode resgatar até o fim da janela. A validação só
responde `exhausted` se o dono **reduzir o limite depois**, abaixo dos
resgates já feitos. Reduzir abaixo dos já pegos é permitido: a campanha
fica `exhausted` e ninguém pega mais.

**Campanha:** título de 3 a 80 caracteres, descrição/regras opcional até
300, `endsAt` obrigatório (futuro para campanha ativa; pausada pode ter
`endsAt` passado, para editar campanha vencida), `startsAt` opcional
(omitido = vale desde já, sempre antes do fim), `isActive` omitido assume
`true` na criação e preserva o estado na edição. Máximo de **20 campanhas
por local**. O DTO do dono traz `claimedCount`, `redeemedCount`,
`remainingCount` (`null` sem limite) e `status` calculado: `active`,
`paused`, `scheduled` (começa no futuro), `expired` ou `exhausted` —
precedência `expired` > `paused` > `scheduled` > `exhausted` > `active`.
Excluir a campanha exclui os cupons pegos dela em cascata. Pausar some do
público e a validação responde `paused`, mas os códigos já pegos voltam a
valer se o dono reativar dentro da janela (reativar campanha vencida é
400: edite o `endsAt`). O campo opcional `pointsCost` (null/0 = campanha
normal; 10–10000 = **recompensa de pontos de fidelidade**, só logado com
saldo pega) vem nos DTOs do dono e público — ver **Pontos e fidelidade**.

**Pegar cupom (sem login):** o front gera um token aleatório guardado no
aparelho e envia no header **`X-Device-Token`** (só header, sem body); o
servidor grava **só o hash SHA-256** dele — nunca o token, nunca IP ou
user-agent, mesmo padrão das avaliações. **Um cupom por aparelho por
campanha** (índice único campanha + hash): pegar de novo devolve o
**mesmo código** com `alreadyClaimed: true`, inclusive já usado ou
expirado, com o `status` correspondente (`claimed`, `redeemed` ou
`expired`), sem contar de novo no limite nem na métrica. Cupom novo só
com campanha ativa, dentro da janela e abaixo do limite — fora disso,
**409** em português (pausada / ainda não começou / vencida / esgotada).
O código é curto e legível, **`MARE-XXXX-XXXX`** com alfabeto sem
caracteres ambíguos (sem I, L, O, 0, 1), gerado com RNG criptográfico e
único no banco. A corrida pelo último cupom é serializada por lock da
linha da campanha dentro de transação (idem o resgate: o mesmo código
não resgata duas vezes). Contenção de abuso: no máximo **30 chamadas por
minuto por IP** somando claim + status em lote (contagem só em memória; o
IP nunca é gravado).

**Validar no balcão (dono):** `POST /parking-lots/{id}/coupons/validate`
com `{ "code": "MARE-XXXX-XXXX" }` — a normalização aceita
maiúsculas/minúsculas, espaços e hífens opcionais, com ou sem o prefixo
`MARE` (até só os 8 caracteres). Responde **200 para todos os desfechos de
negócio**, com `status` + `message` pronta em português para a tela:
`redeemed` (resgatado agora, uso único), `alreadyUsed`, `expired`,
`exhausted`, `notFound`, `wrongPlace` (cupom de outro local — sem vazar a
campanha alheia: `campaignId`/`title` vêm `null`), `notStarted` e
`paused`. Só código vazio é 400, local de outro dono é 404 e sem login é
401.

**"Meus cupons":** `POST /public/coupons/status` com
`{ "codes": [...] }` (máximo de 100) devolve os conhecidos com
local/campanha e `status` `claimed`, `redeemed`, `expired` ou `paused`
(campanha pausada — ou reagendada para o futuro — depois de pego), na
ordem pedida; desconhecidos são **omitidos** (o front limpa os códigos
mortos comparando o que pediu com o que voltou) e repetidos contam uma
vez. Lista vazia ou acima do teto é 400.

**Cards e busca:** busca pública, detalhe, `by-ids` e DTO do dono trazem
`hasCoupon`/`couponCount` — campanhas **pegáveis agora** (ativas, na
janela e não esgotadas), numa consulta agrupada só (sem N+1). A busca
aceita `onlyWithCoupon=true`. No detalhe, `GET
/public/parking-lots/{id}/coupons` lista as campanhas ativas na janela —
**esgotada aparece marcada** `status: "exhausted"` (para a tela mostrar o
estado em vez de sumir); pausada, futura e expirada ficam fora.

**Métricas:** claim novo registra `couponClaim` e resgate de verdade
registra `couponRedeem`, **pelo servidor**, na mesma transação da escrita;
o endpoint público de eventos recusa esses tipos (400). No painel
aparecem como `couponClaims`/`couponRedeems` nos totais, na série diária
e na variação (seção **Métricas do painel do dono**).

**Com conta (opcional):** o claim aceita JWT opcional — logado, o cupom
vincula na conta (um por conta por campanha, de qualquer aparelho; já
tendo pelo aparelho, vincula o mesmo código) e o header
`X-Device-Token` é dispensável; `GET /me/coupons` lista os vinculados e
`POST /me/coupons/merge` funde os do aparelho no login. Sem login (ou
com token inválido/expirado), tudo igual ao descrito acima. Detalhes e
conflitos do merge na seção **Conta do visitante**.

Endpoints:

| Método e rota | Quem | O que faz |
|---|---|---|
| `GET /parking-lots/{id}/coupons` | dono | Campanhas com contadores e status, recentes primeiro; outro dono 404 |
| `POST /parking-lots/{id}/coupons` | dono | Cria campanha (201; máx. 20/local; validação 400 em português) |
| `PUT /parking-lots/{id}/coupons/{campaignId}` | dono | Edita a campanha (isActive omitido preserva) |
| `PATCH /parking-lots/{id}/coupons/{campaignId}/active` `{ isActive }` | dono | Pausa/reativa (reativar vencida é 400) |
| `DELETE /parking-lots/{id}/coupons/{campaignId}` | dono | Exclui a campanha e os cupons pegos dela (204) |
| `POST /parking-lots/{id}/coupons/validate` `{ code }` | dono | Valida/resgata no balcão (200 com status + mensagem; vazio 400) |
| `GET /public/parking-lots/{id}/coupons` | público | Campanhas ativas na janela (esgotada marcada); local inativo 404 |
| `POST /public/parking-lots/{id}/coupons/{campaignId}/claim` (header `X-Device-Token`) | público | Pega o cupom ou devolve o mesmo código (`alreadyClaimed`); fora da janela/pausada/esgotada 409 |
| `POST /public/coupons/status` `{ codes }` | público | Status de até 100 códigos; desconhecidos omitidos |

## Conta do visitante

Quem usa a Maré pode criar conta (o mesmo `/auth/register` e
`/auth/login` de sempre — **visitante e dono de local são a mesma
conta**) para sincronizar favoritos, cupons e avaliações entre
aparelhos. **Conta continua opcional**: buscar, favoritar no aparelho,
pegar cupom e avaliar funcionam sem login, exatamente como antes; nada
do fluxo anônimo muda. Migration `AddVisitorAccount` nos dois providers
(scripts `database/AddVisitorAccount.sql` e
`database/PostgresAddVisitorAccount.sql`): tabela `UserFavorites` e
coluna opcional `UserId` em `CouponClaims`/`Reviews`, com índice único
filtrado garantindo **um cupom por conta por campanha** e **uma
avaliação por conta por local** sem impedir os registros anônimos
(`UserId` nulo).

**Perfil (`/me`, Bearer):** `GET /me` devolve `{ id, name, email,
createdAt, placesCount, avatarUrl, ... }` (locais cadastrados,
incluindo desativados; `avatarUrl` é a foto de perfil, `null` sem
foto — o login/cadastro também devolve `user.avatarUrl`);
`PATCH /me { name }` troca o nome de exibição (2–120 caracteres, erro
400 `{ "error": "..." }` em português) e devolve o perfil;
`POST /me/change-password { currentPassword, newPassword }` confere a
senha atual (errada = 400), exige a nova com 8–100 caracteres e
**invalida links de recuperação pendentes** (JWTs já emitidos seguem
válidos até vencer — são stateless). Sem token é 401; token de conta já
excluída também é 401 aqui. O e-mail só aparece no perfil e na
exportação da própria conta — **nenhum DTO público carrega e-mail** (nem
`userId` de quem avaliou/pegou cupom).

**Foto de perfil (`/me/avatar`, Bearer):** `POST /me/avatar`
(multipart/form-data, campo `file`) envia ou troca a foto — JPEG,
PNG ou WebP de até **5 MB**, com a mesma validação real da galeria
(extensão + content-type + assinatura/magic bytes; arquivo renomeado
não passa). Inválida é **400 `{ "error": "..." }`** em português e a
foto atual fica; sem token é 401; teto anti-abuso de 30/min por IP
(429). A imagem vai para o storage existente em **chave própria de
avatar** (`avatars/<userId>/<guid>.ext` no R2/S3,
`/uploads/avatars/<userId>/<guid>.ext` no Local — seção **Storage de
fotos**), a URL nova é gravada em `Users.AvatarUrl` (migration
`AddUserAvatar` nos dois providers; scripts
`database/AddUserAvatar.sql` e `database/PostgresAddUserAvatar.sql`)
e a foto anterior é apagada do storage **best-effort** depois de
gravar (falha ao apagar não desfaz a troca; se o banco não gravar, o
arquivo novo é removido). `DELETE /me/avatar` remove a foto
(`avatarUrl` volta a `null`, arquivo apagado best-effort) e é
**idempotente** (sem foto também é sucesso). **Os dois devolvem o
perfil atualizado** (mesmo formato do `GET /me`). Onde a foto
aparece: `avatarUrl` no perfil/login e na exportação de dados;
`authorAvatarUrl` nas avaliações públicas e na área do dono (e em
`GET /me/reviews`) — **`null` para avaliação anônima** ou conta sem
foto, e o e-mail/id da conta continuam fora do DTO público;
`avatarUrl` na lista de usuários do admin
(`GET /admin-api/users`, respostas de plano/bloqueio, solicitações
de dono e dono do local em `ownerAvatarUrl`); e
`customerAvatarUrl` para o dono nas reservas recebidas (lista do
local, central `/me/owner-reservations` e ações) e nos pedidos da
comanda (área do dono; no cliente continua `null`, como o
`customerName`). Excluir a conta (pela própria pessoa ou pelo admin)
apaga também o arquivo da foto, best-effort, depois do commit.

**Favoritos da conta:** `GET /me/favorites` devolve `[{ parkingLotId,
createdAt }]` (recentes primeiro; os cards vêm do `by-ids` público);
`PUT /me/favorites/{parkingLotId}` e `DELETE` são **idempotentes**
(local inexistente = 404 no PUT; **inativo é aceito** e volta a aparecer
se reativar); `POST /me/favorites/merge { parkingLotIds: [...] }`
funde a lista do aparelho no login — teto de 200 ids (acima = 400),
repetidos/já favoritados não duplicam, id inexistente é ignorado — e
devolve a lista final.

**Cupons da conta:** o claim público aceita **JWT opcional**. Logado, o
cupom nasce vinculado e vale um por conta por campanha: pegar de outro
aparelho devolve o mesmo código (`alreadyClaimed: true`); já tendo pelo
aparelho, o cupom existente é **vinculado** em vez de nascer um segundo;
se o cupom deste aparelho já é de **outra** conta, é 409 (vínculo nunca
é roubado). Logado, o header `X-Device-Token` é dispensável. Sem login
ou com token inválido/expirado, o claim segue anônimo como sempre —
inclusive pegar de novo no aparelho um cupom já vinculado devolve o
mesmo código (quem tem o aparelho tem o código). `GET /me/coupons`
lista os vinculados no mesmo formato/status do status em lote
(`claimed`/`redeemed`/`expired`/`paused`). `POST /me/coupons/merge
{ deviceToken }` vincula os cupons anônimos do aparelho (pelo hash do
token), ignorando os já da conta ou de outra conta; **conflito** (a
conta já tem cupom da campanha e o aparelho tem outro anônimo): fica um
só benefício, o da conta — o duplicado anônimo ainda utilizável é
**invalidado/apagado** (não vira um segundo código válido no balcão e
libera a vaga no limite de pegos); duplicado já resgatado ou de
campanha vencida fica anônimo, como histórico. Devolve a lista final.

**Avaliações da conta:** o `POST` público aceita **JWT opcional**.
Logado, vincula na conta (uma por conta por local: reenviar de outro
aparelho/token atualiza a mesma), o nome de exibição é opcional
(padrão: nome da conta) e o `reviewerToken` também; já tendo uma
anônima neste aparelho, ela é vinculada e atualizada; se a do aparelho
já é de outra conta, é 409. `GET /me/reviews` lista as próprias com
nome do local (incluindo ocultas pela moderação, `isHidden`);
`PATCH /me/reviews/{id} { rating?, authorName?, comment? }` edita
(omitido não mexe, `comment: ""` limpa) e `DELETE /me/reviews/{id}`
apaga — só as próprias, alheia/anônima/inexistente é 404.
`POST /me/reviews/merge { deviceToken }` vincula as anônimas do
aparelho; **conflito** por local mantém a da conta e **apaga a
duplicada anônima** (uma pessoa, uma nota na média). O dono do local
continua sem editar nota alheia (só oculta/responde) e avaliar o
próprio local continua permitido, como sempre foi.

**Exportação:** `GET /me/export` devolve num JSON só (com
`Content-Disposition: attachment; filename="mare-meus-dados.json"`) o
perfil (com `avatarUrl`), os favoritos (id + nome do local), os cupons vinculados, as
avaliações próprias, os locais próprios em resumo e as preferências da
central de alertas (`notificationPreferences`) — só da própria conta.
Registro anônimo só do aparelho não entra: sem vínculo, o servidor não
sabe que é da pessoa. Os avisos da central em si também não entram
(recados gerados pelo servidor, com retenção própria — seção
**Alertas da Maré**).

**Excluir a conta:** `DELETE /me { password, confirmDeletePlaces? }`
exige a senha atual (errada = 400) e exclui **de verdade** — inclusive
os avisos da central de alertas (FK em cascata). Se a conta
tiver locais (incluindo desativados) e `confirmDeletePlaces` não vier
`true`, responde **409 `{ error, placesCount }`** orientando e nada é
apagado. Confirmando (ou sem locais), numa transação só: locais
próprios são apagados fisicamente com todos os filhos (fotos — arquivo
inclusive —, cardápio, câmeras, campanhas e os cupons pegos nelas,
avaliações do local, métricas e favoritos de qualquer conta para eles);
favoritos da conta são apagados; cupons vinculados em locais de
terceiros são **desvinculados** (`UserId` nulo) e o código já emitido
**continua validável** no balcão, anônimo; avaliações próprias em
locais de terceiros são **anonimizadas** (sem vínculo, nome
"Visitante", hash do aparelho trocado por um aleatório — a nota fica
para a média, mas ninguém edita/apaga/revincula); tokens de recuperação
e a conta somem, e o e-mail fica livre para um cadastro novo (que não
herda nada).

**Privacidade e limites, em resumo:** isolamento total por conta
(registro alheio = 404); merge só vincula registro sem dono ou já da
própria conta, nunca rouba; o servidor continua guardando só o hash
SHA-256 do token do aparelho (nunca o token, IP ou user-agent); os
limites anti-abuso existentes seguem valendo e trocar senha/excluir
conta/merges têm teto de 30 chamadas/min por IP (contagem só em
memória). Em produção, o Caddy do pacote de deploy já repassa `/me` e
`/me/*` para a API (ver README do `parking-deploy`).

## Banco de dados: SQL Server ou PostgreSQL

O Maré roda nos **dois bancos**, com um modelo só:

| | SQL Server (padrão) | PostgreSQL |
|---|---|---|
| Quando | Desenvolvimento local e deploy em VPS paga | Deploy **gratuito** na Oracle Cloud Always Free (VM ARM; a imagem do SQL Server não roda em ARM) |
| Configuração | Nada — é o padrão | `Database:Provider = "Postgres"` (ou variável `Database__Provider=Postgres`) |
| Connection string | `Server=...;Database=ParkingDb;User Id=...;Password=...` | `Host=...;Port=5432;Database=parking;Username=...;Password=...` |
| Contexto EF | `SqlServerParkingDbContext` | `PostgresParkingDbContext` |
| Migrations | `Data/Migrations/SqlServer` (históricas + as de cada etapa) | `Data/Migrations/Postgres` (inicial completa + as de cada etapa) |

A connection string fica sempre em `ConnectionStrings:DefaultConnection`
(ou `ConnectionStrings__DefaultConnection` em produção) — só o formato muda.
Valor de `Database:Provider` desconhecido faz a API falhar na subida com
mensagem clara; ela nunca troca de banco silenciosamente. O `/health`
responde qual provider está em uso (`"provider": "SqlServer"` ou
`"Postgres"`), e `--migrate` / `Database__ApplyMigrations=true` funcionam
nos dois, logando o provider e as migrations aplicadas. O seed de
demonstração (`--seed`, só em Development) também funciona nos dois.

### Alternar localmente para PostgreSQL (testar a variante)

1. Suba um PostgreSQL local (Docker, por exemplo):
   `docker run -d --name parking-postgres -e POSTGRES_DB=parking -e POSTGRES_USER=parking -e POSTGRES_PASSWORD=dev -p 5432:5432 postgres:16-alpine`
2. No seu `appsettings.Development.json`, adicione/ajuste:

   ```json
   "Database": { "Provider": "Postgres" },
   "ConnectionStrings": {
     "DefaultConnection": "Host=localhost;Port=5432;Database=parking;Username=parking;Password=dev"
   }
   ```

3. Aplique as migrations do Postgres (comando abaixo) e rode a API como
   sempre (`--launch-profile http`). Para voltar ao SQL Server, reverta as
   duas configurações — cada banco guarda os próprios dados; nada é copiado
   de um para o outro automaticamente.

### Comandos `dotnet ef` por provider

Como há dois contextos, **todo** comando precisa de `--context`. A
connection string é lida do `appsettings.Development.json` (ou das variáveis
`PARKING_CONNECTION_STRING` / `ConnectionStrings__DefaultConnection`) e
precisa ser do provider do contexto escolhido. Gerar migration
(`migrations add`) não conecta no banco — basta uma connection string com
formato válido; aplicar (`database update`) conecta.

**SQL Server** (Windows PowerShell; no Linux/macOS troque `\` por `/`):

```powershell
dotnet ef migrations list   --project src\Parking.Infrastructure --startup-project src\Parking.Api --context SqlServerParkingDbContext
dotnet ef database update   --project src\Parking.Infrastructure --startup-project src\Parking.Api --context SqlServerParkingDbContext
dotnet ef migrations script --idempotent --project src\Parking.Infrastructure --startup-project src\Parking.Api --context SqlServerParkingDbContext -o database\Script.sql
dotnet ef migrations add NomeDaMudanca --project src\Parking.Infrastructure --startup-project src\Parking.Api --context SqlServerParkingDbContext --output-dir Data\Migrations\SqlServer
```

**PostgreSQL** (idem):

```powershell
dotnet ef migrations list   --project src\Parking.Infrastructure --startup-project src\Parking.Api --context PostgresParkingDbContext
dotnet ef database update   --project src\Parking.Infrastructure --startup-project src\Parking.Api --context PostgresParkingDbContext
dotnet ef migrations script --idempotent --project src\Parking.Infrastructure --startup-project src\Parking.Api --context PostgresParkingDbContext -o database\PostgresScript.sql
dotnet ef migrations add NomeDaMudanca --project src\Parking.Infrastructure --startup-project src\Parking.Api --context PostgresParkingDbContext --output-dir Data\Migrations\Postgres
```

Linux/macOS, os mesmos comandos com barras normais, por exemplo:

```bash
dotnet ef database update --project src/Parking.Infrastructure --startup-project src/Parking.Api --context PostgresParkingDbContext
```

> **REGRA DE OURO:** toda mudança de modelo (entidade/coluna/índice novo)
> gera migration **nos dois providers**, com o mesmo nome, na mesma etapa —
> um `migrations add` para cada contexto, cada um na sua pasta
> (`--output-dir`). Se gerar só num, o outro banco fica para trás e o erro
> só aparece no deploy. Confira com
> `dotnet ef migrations has-pending-model-changes --context <Contexto>`
> nos dois: tem que responder "No changes have been made to the model".

Detalhes de comportamento iguais nos dois bancos: a busca pública ignora
caixa e acento porque a normalização é feita na aplicação (não depende de
collation/`unaccent`); datas são sempre UTC (`timestamptz` no Postgres);
horários `TimeOnly` viram `time` nos dois; comodidades (flags) viram `int`/
`integer`; preços `decimal(10,2)`/`numeric(10,2)`. Na etapa multi-tipo,
`Type`/`LiveStatus` são texto com os códigos da API (`"parking"`,
`"beachKiosk"`, `"bar"`; `"unknown"`, `"quiet"`, `"moderate"`, `"busy"`),
`Tags` é JSON texto e `Description`/`PriceLevel`/`LiveStatusUpdatedAt` são
colunas simples — migration `AddPlaceTypes` nos dois providers (SQL Server
`20261224182932`, PostgreSQL `20261224182943`; scripts idempotentes
`database/AddPlaceTypes.sql` e `database/PostgresAddPlaceTypes.sql`).
Na etapa do cardápio, a migration é `AddMenu` nos dois providers (SQL
Server `20261224193454`, PostgreSQL `20261224193513`; scripts
idempotentes `database/AddMenu.sql` e `database/PostgresAddMenu.sql`):
cria `MenuCategories` e `MenuItems` (preço `decimal(10,2)`/
`numeric(10,2)`, 0 = consultar) com cascata categoria → itens. O item
carrega também o `ParkingLotId` denormalizado (contagem/teto por local
sem join), com FK `Restrict` de propósito: cascata nos dois caminhos
(lote → itens e lote → categorias → itens) é recusada pelo SQL Server
(multiple cascade paths) e a exclusão do local é lógica. Na etapa das
câmeras, a
migration é `AddPlaceCameras` nos dois providers (SQL Server
`20261224200153`, PostgreSQL `20261224200225`; scripts idempotentes
`database/AddPlaceCameras.sql` e `database/PostgresAddPlaceCameras.sql`):
cria `PlaceCameras` (nome, `StreamUrl` até 2048, `Kind` texto
`"hls"`/`"snapshot"`, `IsPublic`, `SortOrder`, `ConsentAcceptedAt`
nullable) com FK em cascata para o local e índice
`(ParkingLotId, SortOrder)`. O evento `cameraView` não entra em
migration: é só um valor novo do enum inteiro de `ParkingLotEvents`.
Na etapa do CEP, a migration é `AddPostalCode` nos dois providers
(SQL Server `20261224213416`, PostgreSQL `20261224213435`; scripts
idempotentes `database/AddPostalCode.sql` e
`database/PostgresAddPostalCode.sql`): adiciona a coluna opcional
`PostalCode` em `ParkingLots` (`nvarchar(9)`/`character varying(9)`,
nullable; existentes ficam `null`). Na etapa dos cupons, a migration é
`AddCoupons` nos dois providers (SQL Server `20261225201748`, PostgreSQL
`20261225201800`; scripts idempotentes `database/AddCoupons.sql` e
`database/PostgresAddCoupons.sql`): cria `CouponCampaigns` (FK em cascata
para o local) e `CouponClaims` (código único, índice único
campanha + hash do aparelho, FK em cascata para a campanha e
`ParkingLotId` denormalizado com FK `Restrict` — cascata nos dois
caminhos é recusada pelo SQL Server, mesmo desenho do item de cardápio).
Os eventos `couponClaim`/`couponRedeem` não entram em migration: são só
valores novos do enum inteiro de `ParkingLotEvents`.
Para aplicar só a migration da etapa atual num banco que já está na
etapa anterior:

```powershell
dotnet ef database update --project src\Parking.Infrastructure --startup-project src\Parking.Api --context SqlServerParkingDbContext
# PostgreSQL: --context PostgresParkingDbContext
```

## Próximos passos

- Multi-tipo v2 (quando fizer sentido): o cardápio, as câmeras e a
  reserva de mesa/vaga já chegaram — ver **Cardápio de quiosques e
  bares**, **Câmeras dos locais** e **Reserva de mesa e vaga**.
  Da lista de ideias, clima/condição do mar na página do quiosque e
  "Noite completa" também já chegaram — ver **Clima e condição do mar
  no quiosque** e **Noite completa**.
- Foto em storage de objetos já chegou (S3/R2, ver **Storage de
  fotos**); deploy com domínio/HTTPS e o combo gratuito estão no
  pacote `parking-deploy` (ver abaixo).

## Deploy em produção

O pacote completo de deploy (Docker Compose com Caddy/HTTPS, front, backup
e passo a passo) fica na pasta irmã **`parking-deploy`** — comece pelo
`README.md` dela. Lá estão os caminhos: VPS paga com SQL Server
(`docker-compose.yml`), **gratuito na Oracle Cloud Always Free com
PostgreSQL** (`docker-compose.oracle.yml`, capítulo próprio no README) e o
**combo gratuito Render + Neon + Cloudflare R2/Pages**
(`parking-deploy/PUBLICAR-GRATIS.md` + `render.yaml`: API Docker no
Render free, PostgreSQL no Neon, fotos no R2 via `Storage__Provider=S3`,
front na Pages — com os limites honestos do gratuito, incluindo o sono
da API e o SMTP de saída bloqueado no Render free, que deixa a
recuperação de senha por e-mail para depois sem quebrar o resto).
Este backend já traz o `Dockerfile` de
produção e os ajustes de ambiente (forwarded headers, CORS por variável
— `Cors__AllowedOrigins__0`, `__1`… ou lista separada por vírgula —,
porta pela variável `PORT` quando o hospedeiro injeta, `/health` com
provider do banco e do storage, migrations opt-in via
`Database__ApplyMigrations=true` ou `--migrate`, Swagger só em
Development). Em produção, configuração e
segredos vêm **só de variáveis de ambiente**; o
`appsettings.Development.json` nem entra na imagem (`.dockerignore`).

## Aprovação de locais e administrador

Local novo nasce **aguardando aprovação** e não aparece na busca até o administrador aprovar no painel `/admin` do front. Para virar administrador localmente, adicione ao seu `appsettings.Development.json` (arquivo só seu, fora do Git):

```json
"Admin": { "Emails": ["seu-email@exemplo.com"] }
```

com o e-mail da sua conta de login, reinicie a API e logue de novo — o menu Administração aparece. Em produção, use a variável `Admin__Emails__0`. Migrations: `20261225212503_AddPlaceApproval` (SQL Server) e `20261225212518_AddPlaceApproval` (Postgres), com scripts idempotentes em `database/`. Locais existentes e do seed nascem aprovados.

Na aba **Usuários** do painel, além de bloquear/desbloquear (reversível, para
abuso do dia a dia), o administrador pode **excluir a conta** de um usuário
(`POST /admin-api/users/{id}/delete` com `{ "confirmEmail": "..." }`): a tela
mostra o resumo do que vai embora (locais, cupons pegos e avaliações — campos
`placesCount`, `couponsClaimedCount` e `reviewsCount` de
`GET /admin-api/users`) e pede para digitar o e-mail da conta; o servidor
confere a confirmação (sem diferenciar maiúsculas), recusa excluir a própria
conta ou outra conta administradora e registra a exclusão no log (quem
excluiu, quem foi excluído, quando e quantos locais). Os efeitos são os mesmos
da exclusão pela própria pessoa (`DELETE /me`, mesmo núcleo de código): locais
e filhos apagados com os arquivos de foto, favoritos/avisos somem, cupons
pegos em locais de terceiros desvinculados e ainda validáveis, avaliações em
locais de terceiros anonimizadas como "Visitante" mantendo a nota, tokens de
recuperação apagados e e-mail livre para cadastro novo. Sem migration nova.

## Validação de dono de estabelecimento

A conta continua **única** (visitante e dono são a mesma conta), mas agora o
cadastro distingue a intenção: **visitante não passa por aprovação nenhuma**;
quem quer cadastrar locais precisa do **acesso de dono aprovado pela
administração** antes. O status fica na própria conta (`ownerAccessStatus`):
`"none"` (visitante, nunca pediu), `"pending"` (aguardando análise),
`"approved"` (pode cadastrar locais) ou `"rejected"` (recusado, pode reenviar).
Administrador (`Admin:Emails` no servidor) pode cadastrar locais independente
do status. A última solicitação fica gravada na conta (`ownerRequest`, sem
tabela separada); é `null` para quem nunca pediu — inclusive dono aprovado pelo
grandfather/seed.

**Cadastro** — `POST /auth/register` aceita, além de `name`/`email`/`password`:

```json
{
  "name": "Maria Silva",
  "email": "maria@exemplo.com",
  "password": "senha-forte",
  "accountType": "owner",
  "ownerRequest": {
    "establishmentName": "Bar da Maria",
    "placeType": "bar",
    "city": "Santos",
    "phone": "(13) 99999-0000"
  }
}
```

`accountType` omitido ou `"visitor"` cria visitante (`"none"`, como sempre).
`"owner"` exige `ownerRequest` válido — nome do estabelecimento de 2 a 120
caracteres, `placeType` `"parking"`/`"beachKiosk"`/`"bar"`, cidade de 2 a 80 e
telefone de 8 a 20 caracteres; inválido/ausente é **400 `{ error }` em
português e a conta não é criada**. Conta de dono nasce `"pending"` com os
dados da solicitação gravados. A resposta (`AuthResponse`, também no login) traz
em `user`: `ownerAccessStatus`, `canCreatePlaces` (true se `approved` ou
administrador) e `ownerRequest` (`{ establishmentName, placeType, city, phone,
rejectionReason, requestedAtUtc, reviewedAtUtc }` ou `null`). Os mesmos três
campos vêm em `GET /me`, na resposta do `PATCH /me` e, por consequência, no
perfil da exportação (`GET /me/export`).

**Pedir depois** — visitante (`"none"`) ou recusado (`"rejected"`) envia/reenvia
em `POST /me/owner-request` com `{ establishmentName, placeType, city, phone }`:
volta para `"pending"`, limpa o motivo da recusa e atualiza `requestedAtUtc`;
devolve o perfil atualizado (200). Já `"pending"` é 400 ("já está em análise");
já `"approved"` ou conta administradora também é 400 claro.

**Administração** — no painel `/admin` (endpoints `/admin-api`, só admin; outro
autenticado é 403, anônimo é 401):

- `GET /admin-api/owner-requests?status=pending|approved|rejected` — omitido é
  a fila `pending`, **mais antigas primeiro**; status inválido é 400. Cada item:
  `{ userId, name, email, isBlocked, ownerAccessStatus, establishmentName,
  placeType, city, phone, rejectionReason, requestedAtUtc, reviewedAtUtc,
  createdAt }`. Só aparece quem de fato solicitou (grandfather/seed não entra).
- `POST /admin-api/owner-requests/{userId}/approve` — aprova (só de `pending`,
  senão 400; usuário inexistente ou sem solicitação é 404), grava
  `reviewedAtUtc`, limpa o motivo e devolve o item atualizado.
- `POST /admin-api/owner-requests/{userId}/reject` com `{ "reason": "..." }` —
  motivo obrigatório (sem motivo é 400; máx. 500 caracteres), mesmas regras de
  status/404, devolve o item atualizado.
- `GET /admin-api/summary` ganha `pendingOwnerRequests` e cada usuário de
  `GET /admin-api/users` ganha `ownerAccessStatus`.

Aprovação e recusa **avisam o solicitante por e-mail** (recusa com o motivo),
pelo mesmo `IEmailSender` das decisões de local: com SMTP configurado envia
texto + HTML no tema Maré; sem SMTP, em Development o aviso sai no console da
API e fora só registra a ausência — falha de envio não desfaz a decisão.

**Trava no servidor** — criar local (`POST /parking-lots`) exige
`canCreatePlaces`: sem permissão é **403** com a orientação do caso (pending:
"ainda está em análise"; visitante: pede na área da conta; recusado: mostra que
foi recusada, com o motivo, e que pode reenviar). Editar/gerenciar locais
existentes **não muda** — quem já tem local continua gerenciando. Bloqueio de
usuário continua valendo como antes (não loga e token antigo é recusado).

**Migration e grandfather** — `20261225215748_AddOwnerAccess` (SQL Server) e
`20261225215805_AddOwnerAccess` (Postgres), com scripts idempotentes
`database/AddOwnerAccess.sql` e `database/PostgresAddOwnerAccess.sql`: colunas
novas em `Users` (status com default `"none"`, dados da solicitação, motivo e
carimbos, índice no status) e um `UPDATE` de grandfather dentro da própria
migration/script marcando **`approved` todo usuário que já tem pelo menos um
local** — quem já cadastrava continua cadastrando, sem solicitar nada. A conta
demo do seed nasce/garante `approved` (idempotente: rodar o seed de novo não
duplica nada). Aplique como as outras:
`dotnet ef database update --project src\Parking.Infrastructure --startup-project src\Parking.Api --context SqlServerParkingDbContext`
(ou o script idempotente no SSMS; no Postgres, troque o contexto/script).

## Alertas da Maré (central de avisos)

Quem tem conta ganha uma **central de avisos** (`/me/notifications`):
o **servidor é a fonte** — nenhum aviso nasce de pedido do front; cada
um é gerado no fluxo que o provoca, depois que a operação principal já
gravou (falha de aviso nunca desfaz campanha, movimento ou decisão).
Isolamento total por conta: aviso de outro usuário é **404**, sem token
é 401, e conta bloqueada não recebe aviso novo. Sem conta, nada muda
(favoritar/pegar cupom anônimo continua igual — só não há central).

**Tipos** (`type` / `category` / quando nasce / link):

| type | category | Quando | linkUrl |
|---|---|---|---|
| `couponNew` | `coupons` | Dono cria campanha **ativa** ou ativa campanha pausada (PATCH `active` ou edição) em local **aprovado** → quem favoritou o local, exceto o dono | `/local/{id}` |
| `couponExpiring` | `coupons` | Cupom pego **pela conta**, não usado, cuja campanha vence em até **48h** (e ainda não venceu) — gerado preguiçosamente ao listar avisos e ao pedir o contador | `/meus-cupons` |
| `placeQuiet` | `movement` | `liveStatus` de quiosque/bar muda **para** `quiet` (de outro valor; PATCH `live-status` ou edição do local) → quem favoritou, exceto o dono | `/local/{id}` |
| `spotsAvailable` | `movement` | Estacionamento com **0 vagas** volta a ter vaga (PATCH `availability` ou edição do local) → quem favoritou, exceto o dono | `/local/{id}` |
| `ownerRequestApproved` | `decisions` | Administração aprova a solicitação de dono → solicitante | `/meus-locais` |
| `ownerRequestRejected` | `decisions` | Administração recusa a solicitação de dono (com o motivo) → solicitante | `/conta` |
| `placeApproved` | `decisions` | Administração aprova **ou reativa** um local → dono do local | `/meus-locais` |
| `placeRejected` | `decisions` | Administração recusa um local (com o motivo) → dono do local | `/meus-locais` |
| `placeSuspended` | `decisions` | Administração suspende um local (motivo quando houver) → dono do local | `/meus-locais` |
| `placeEventNew` | `events` | Dono cria evento **ativo** ou reativa evento pausado em local **aprovado** → quem favoritou o local, exceto o dono | `/local/{id}` |
| `pointsEarned` | `points` | Cupom vinculado à conta validado pelo dono rendeu **+10 pontos** → a conta dona do cupom, exceto dono do local e conta bloqueada (dedupe por claim) | `/meus-pontos` |
| `adminOwnerRequest` | `admin` | Solicitação de dono nova (cadastro como dono, visitante pedindo ou reenviando após recusa) → cada conta administradora (`Admin:Emails`), exceto o autor | `/admin?aba=owners` |
| `adminPlacePending` | `admin` | Local novo aguardando aprovação ou local recusado reenviado → cada conta administradora, exceto o autor | `/admin?aba=queue` |

Título/corpo vêm prontos em português claro do servidor (citando local,
cupom e evento quando é o caso — o `placeEventNew` diz quando: "toda
sexta às 18:00" ou "no dia 31/12/2026 às 22:00"; o vencimento do `couponExpiring` sai em
`dd/MM às HH:mm` no fuso de São Paulo). Os **e-mails de decisão
continuam** exatamente como antes — a central é um canal a mais.

**Preferências** — `GET/PUT /me/notification-preferences` com
`{ coupons, movement, decisions, events, points, reservations, admin }`
(todas nascem `true`; o PUT exige `coupons`/`movement`/`decisions`,
payload parcial é 400; `events`, `points`, `reservations` e `admin`
são as categorias novas e omitido/`null` **preserva** o valor atual,
para cliente antigo não desligar nem religar sem querer). **Categoria desligada não gera
aviso novo**; avisos já gerados continuam na central até a retenção
limpar. As preferências também vão na exportação (`GET /me/export`,
campo `notificationPreferences`); excluir a conta apaga os avisos em
cascata.

**Endpoints da central** (Bearer):

- `GET /me/notifications?take=50` → `{ items: [{ id, type, category,
  title, body, linkUrl, placeId, createdAtUtc, readAtUtc, isRead }],
  unreadCount }`, recentes primeiro; `take` omitido é 50 e o teto é
  100 (valores fora da faixa são ajustados para 1–100).
- `GET /me/notifications/unread-count` → `{ unreadCount }` (badge).
- `POST /me/notifications/{id}/read` → `{ unreadCount }` atualizado;
  já lido é sucesso idempotente (mantém o carimbo original).
- `POST /me/notifications/read-all` → `{ unreadCount: 0 }`.

**Dedupe, anti-spam e retenção:**

- `couponNew`: **um por conta por campanha** (chave de dedupe +
  índice único no banco) — pausar/reativar não duplica; quem favoritar
  depois e a campanha reativar, recebe então.
- `placeEventNew`: **um por conta por evento** (dedupe
  `placeEventNew:{eventId}` + índice único) — pausar/reativar não
  duplica; evento criado em local pendente não gera aviso retroativo
  quando o local é aprovado (só criação/reativação em local aprovado
  gera); editar sem reativar não gera.
- `couponExpiring`: **um por cupom pego** (dedupe por claim), gerado
  de forma preguiçosa e idempotente na listagem/contador — listar de
  novo não duplica, e corrida entre listagem e contador é absorvida
  pelo índice único sem quebrar a resposta.
- Movimento (`placeQuiet`/`spotsAvailable`): no máximo **1 aviso do
  mesmo tipo por conta+local a cada 6h** — oscilar quiet↔busy ou
  lotar/liberar vaga em sequência não vira spam. Só a **transição**
  conta (ficar quiet já estando quiet não avisa).
- Retenção preguiçosa ao listar/contar: apaga avisos **lidos há mais
  de 90 dias** e mantém no máximo os **100 mais recentes** por conta.
  Se a faxina falhar, a listagem responde do mesmo jeito e a próxima
  tenta de novo.

**Migration** — `20261225222941_AddNotifications` (SQL Server) e
`20261225223003_AddNotifications` (Postgres), com scripts idempotentes
`database/AddNotifications.sql` e `database/PostgresAddNotifications.sql`:
tabela `UserNotifications` (`Id`, `UserId` FK em cascata, `Type`,
`Category`, `Title`, `Body`, `LinkUrl`, `PlaceId` nullable com FK em
cascata para o local, `DedupeKey` nullable, `CreatedAtUtc`,
`ReadAtUtc` nullable; índices `(UserId, CreatedAtUtc)`,
`(UserId, ReadAtUtc)`, único filtrado `(UserId, DedupeKey)` e
`(UserId, Type, PlaceId, CreatedAtUtc)` para o anti-spam) e três
colunas booleanas em `Users` (`NotifyCoupons`, `NotifyMovement`,
`NotifyDecisions`, default `true` — contas existentes entram
recebendo avisos). O seed não semeia avisos (continua idempotente como
sempre). Aplique como as outras:
`dotnet ef database update --project src\Parking.Infrastructure --startup-project src\Parking.Api --context SqlServerParkingDbContext`
(ou o script idempotente; no Postgres, troque o contexto/script).

Com o app aberto, o aviso novo chega na hora pelo tempo real
(`notificationCreated` no hub SignalR — seção **Tempo real (SignalR)**).

Com o app fechado, o mesmo aviso também vai para o celular de quem
ativou os **avisos push** (Web Push/VAPID) — é só mais um canal de
entrega do mesmo aviso, logo após gravar, respeitando a mesma
preferência de categoria (categoria desligada não gera aviso, logo
não gera push). A central continua sendo a fonte da verdade: push
perdido não perde o aviso. Ver a seção **Avisos push no celular
(Web Push/VAPID)**.

## Agenda de eventos e happy hour

Cada local — **estacionamento, quiosque ou bar** — tem uma agenda de
eventos: happy hour de sexta, música ao vivo no sábado, feijoada,
jogo na TV, festa numa data, promoção... O dono cadastra até **30
eventos por local** (ativos + pausados) e o visitante vê as próximas
ocorrências, o selo "Hoje" no card e o filtro **acontecendo hoje** da
busca.

**Categorias** (`category`): `liveMusic` (música ao vivo),
`happyHour`, `feijoada`, `sportsTv` (esporte na TV), `party` (festa),
`promotion` (promoção) e `other` (outro).

**Recorrência** (`recurrence`): `none` = evento **único** numa data
(`eventDate` `"yyyy-MM-dd"` obrigatória, `weekday` null); `weekly` =
**toda semana** no mesmo dia (`weekday` obrigatório, 0 = domingo …
6 = sábado, o `DayOfWeek` do .NET; `eventDate` null). Campo do outro
modo enviado junto é **normalizado para null** (ignorado, não é erro).
`startTime`/`endTime` são `"HH:mm"` (hora local); `endTime` antes de
`startTime` é **virada de madrugada** (`crossesMidnight: true`, ex.:
22:00–02:00 termina no dia seguinte); iguais é 400. Título de 2 a 120
caracteres, descrição opcional até 500. `isActive` omitido assume
`true` na criação e preserva o estado na edição; pausado some do
público. Evento único com data **no passado é aceito** (não aparece
na agenda pública) — o dono corrige a data depois sem a edição travar.

**Endpoints do dono** (Bearer; outro dono = 404, sem login = 401):

- `GET /parking-lots/{id}/events` → array de eventos (ativos e
  pausados) ordenado: **ativos primeiro**; dentro de cada grupo,
  semanais por `weekday`/horário e depois únicos por data/horário.
- `POST /parking-lots/{id}/events` `{ title, category, description?,
  recurrence, eventDate?, weekday?, startTime, endTime, isActive? }`
  → 201 com o evento (`id`, `parkingLotId`, `title`, `category`,
  `description`, `recurrence`, `eventDate`, `weekday`, `startTime`,
  `endTime`, `crossesMidnight`, `isActive`, `createdAtUtc`,
  `updatedAtUtc`).
- `PUT /parking-lots/{id}/events/{eventId}` (mesmo body) → 200.
- `DELETE /parking-lots/{id}/events/{eventId}` → 204.

Erros de validação são 400 `{ "error": "..." }` em português (título,
categoria/recorrência inválida listando as válidas, data ausente ou
inválida no único, `weekday` ausente ou fora de 0–6 no semanal, horas
inválidas, fim igual ao início, teto de 30). O DTO do dono
(`GET /parking-lots` e detalhe) traz `eventCount` = total cadastrado
(ativos + pausados), para o atalho "Eventos (N)".

**Agenda pública** — `GET /public/parking-lots/{id}/events` (sem
login; local inexistente, inativo ou não aprovado = 404) devolve
`{ items: [...] }` com as **ocorrências** dos eventos ativos: início
de **hoje até hoje + 13 dias** (14 dias a partir de hoje, fuso
**America/Sao_Paulo**), mais a ocorrência de **ontem** que virou a
madrugada e ainda está rolando. Cada item: `eventId`, `title`,
`category`, `description`, `date` (dia em que a ocorrência **começa**,
`"yyyy-MM-dd"`), `startTime`, `endTime`, `crossesMidnight`, `isToday`
(começa hoje — ou começou ontem e ainda está rolando) e `isOngoing`
(rolando agora; início inclusivo, fim exclusivo). Ordenado por
data/hora de início. (O `POST` nesta mesma rota é o registro de
métrica — outra coisa; ver **Métricas**.)

**Nos cards** (busca, detalhe e `by-ids`, mesmo DTO público):
`hasEvents` (tem evento ativo com ocorrência na janela de 14 dias),
`eventCount` (eventos **ativos** cadastrados) e `todayEvent` (`null`
ou `{ eventId, title, category, startTime, endTime,
crossesMidnight, isOngoing }` — o primeiro de hoje por horário; o de
ontem ainda rolando vem primeiro). A busca ganha
`onlyHappeningToday=true` (só locais com evento hoje, mesma regra do
`todayEvent`), combinável com os demais filtros.

**Alerta** — evento que nasce ativo ou é reativado em local aprovado
avisa quem favoritou (exceto o dono, conta bloqueada e quem desligou
a categoria): tipo `placeEventNew`, categoria nova `events`
(preferência `events`, padrão ligada) — ver **Alertas da Maré**.
**Métrica** — abrir a agenda registra `eventView` (individual e em
lote, como `menuView`/`cameraView`) e o painel soma `eventViews` —
ver **Métricas do painel do dono**.

**Seed** — quiosques/bares de exemplo ganham eventos semanais + um
único com data relativa ao dia do seed (hoje/amanhã/próximo sábado) e
um estacionamento ganha promoção semanal, só onde ainda não houver
evento nenhum; rodar de novo não duplica nem gera avisos, e único
vencido não é renovado (os semanais mantêm a agenda viva) — ver
**Seed de locais de exemplo**.

**Migration** — `20261225231758_AddPlaceEvents` (SQL Server) e
`20261225231814_AddPlaceEvents` (Postgres), com scripts idempotentes
`database/AddPlaceEvents.sql` e `database/PostgresAddPlaceEvents.sql`:
tabela `PlaceEvents` (`Id`, `ParkingLotId` FK em cascata para o local
— excluir o local/conta apaga a agenda junto —, `Title`, `Category` e
`Recurrence` como texto com o código da API, `Description` nullable,
`EventDate` `date` nullable, `Weekday` int nullable, `StartTime`/
`EndTime` `time`, `IsActive`, `CreatedAtUtc`, `UpdatedAtUtc`; índice
`(ParkingLotId, IsActive)`) e a coluna `NotifyEvents` em `Users`
(default `true`). Aplique como as outras:
`dotnet ef database update --project src\Parking.Infrastructure --startup-project src\Parking.Api --context SqlServerParkingDbContext`
(ou o script idempotente; no Postgres, troque o contexto/script).

## Pontos e fidelidade

Quem tem conta ganha **pontos de fidelidade** usando cupons e troca os
pontos por **recompensas** dos locais. Conta continua opcional para o
resto da plataforma — mas ponto é da conta: **cupom anônimo usado não
gera ponto** e recompensa só pega logado.

**Ganhar (+10):** quando o dono valida/resgata um cupom **vinculado a
uma conta** (`CouponClaims.UserId` preenchido — pego logado ou fundido
do aparelho no login), a conta ganha **+10 pontos**, **uma vez por
claim**: revalidar (`alreadyUsed`) não credita de novo e corrida de
validação também não (índice único filtrado dos lançamentos `earn` por
claim no banco). Vale para qualquer campanha, inclusive cupom-
recompensa usado depois. O crédito anda na **mesma transação** do
resgate e gera o aviso `pointsEarned` (categoria `points`, link
`/meus-pontos`, título/corpo com +10 e o nome do local) depois do
commit — exceto para o dono do local, conta bloqueada e quem desligou
a preferência `points` (padrão ligada; `PUT
/me/notification-preferences` aceita o campo opcional `points`,
omitido preserva, e o GET expõe `points`).

**Gastar (recompensa):** campanha com `pointsCost` preenchido
(**10 a 10000**; `null`/omitido/`0` = campanha normal, inalterada;
fora da faixa é 400 em português) é recompensa. O dono cria/edita pelo
mesmo CRUD de campanhas e `pointsCost` vem nos DTOs do dono e público.
Pegar recompensa usa o **claim público de sempre**
(`POST /public/parking-lots/{id}/coupons/{campaignId}/claim`):

- **anônimo** (ou token de conta excluída) → **401**
  `{ "error": "Entre na sua conta para trocar pontos por esta recompensa." }`;
- **logado sem saldo** → **400**
  `{ "error": "Você tem X pontos e esta recompensa custa Y. Faltam Z pontos." }`
  com os números reais — nada é debitado nem pego;
- **logado com saldo** → debita o custo e pega o código na **mesma
  transação** (o código aparece em **Meus cupons** como qualquer
  outro). Já tendo o cupom da recompensa na conta, devolve o mesmo
  código **sem debitar de novo**. Pausada/fora da janela/esgotada
  continua 409 e local suspenso/pendente/inativo continua 404, como
  no claim normal.
- **Sem reembolso automático na v1:** se a recompensa expirar sem uso
  (ou a campanha for pausada/excluída depois da troca), os pontos
  **não voltam** sozinhos. É decisão documentada da v1, não bug.

**Saldo e histórico** — `GET /me/points` (Bearer) devolve
`{ balance, transactions, rewards }`:

- `balance`: saldo atual (nunca negativo);
- `transactions`: lançamentos recentes primeiro (teto de 100), cada um
  `{ id, type: "earn"|"spend", points (positivo), description
  (português), placeName (ou null), createdAtUtc }` — o sinal vem do
  `type`;
- `rewards`: recompensas **pegáveis agora** (campanhas com custo,
  ativas, dentro da validade, de local ativo e aprovado, **sem as
  esgotadas**), ordenadas por **custo crescente**, cada uma
  `{ campaignId, title, description, pointsCost, placeId, placeName,
  endsAtUtc, remaining }` (`remaining` = limite − pegos, ou `null`
  sem limite). Pegar é pelo claim público acima, com o `placeId` +
  `campaignId` daqui.

Isolamento total: saldo/histórico são só da própria conta (id do JWT).

**Livro-razão e concorrência:** cada ganho/troca é um lançamento em
`PointTransactions` (`earn`/`spend`, pontos positivos, descrição e nome
do local congelados — o histórico sobrevive à exclusão da
campanha/local; a FK do claim é `SET NULL` e a da conta é cascata) e o
saldo é **materializado** em `Users.PointsBalance`, sempre igual a
`earn − spend` da conta. Crédito e débito rodam na transação da
validação/claim com **lock da linha da campanha e depois da linha do
usuário** (mesma ordem sempre; `FOR UPDATE` no PostgreSQL, `UPDLOCK`
no SQL Server) e relêem o saldo depois do lock: N trocas simultâneas
com saldo para uma só resultam em **um sucesso** e os demais recebem o
400 de saldo — saldo nunca fica negativo nem em corrida (check
constraint `CK_Users_PointsBalance_NonNegative` é a última rede).
Dedupe no banco: índice único filtrado por tipo sobre o claim (um
`earn` e um `spend` por claim).

**Dono, admin e exportação:**

- DTO da campanha do dono traz `pointsIssued`: total de pontos já
  emitidos para visitantes que usaram cupons daquela campanha (o
  custo de fidelidade da campanha, somando todas as contas).
- `GET /admin-api/summary` traz `totalPointsInCirculation` (soma dos
  saldos de todas as contas).
- `GET /me/export` ganha `points: { balance, transactions }` com o
  histórico **completo** no mesmo formato de `/me/points`.
- Excluir a conta (própria ou pela administração, mesmo núcleo) apaga
  os lançamentos em cascata; cupom já emitido é desvinculado e segue
  validável anônimo, sem gerar ponto para ninguém.

**Seed:** uma recompensa de exemplo — "Recompensa de fidelidade
(exemplo)", custo **50**, ativa por 60 dias num estacionamento de
exemplo — só se nenhum local de exemplo tiver recompensa ainda (rodar
de novo não duplica). **Sem pontos fictícios** para ninguém e sem gerar
aviso da central.

**Migration** — `20261227213128_AddLoyaltyPoints` (SQL Server) e
`20261227213220_AddLoyaltyPoints` (Postgres), com scripts idempotentes
`database/AddLoyaltyPoints.sql` e
`database/PostgresAddLoyaltyPoints.sql`: tabela `PointTransactions`
(FK em cascata para a conta, FK `SET NULL` para o claim, índices
`(UserId, CreatedAtUtc)`, `(CampaignId, Type)` e os dois únicos
filtrados de dedupe por claim/tipo), `CouponCampaigns.PointsCost`
(nullable, índice `(PointsCost, IsActive, EndsAtUtc)`) e em `Users` as
colunas `PointsBalance` (default 0, com a check constraint de
não-negativo) e `NotifyPoints` (default `true`). Aplique como as
outras:
`dotnet ef database update --project src\Parking.Infrastructure --startup-project src\Parking.Api --context SqlServerParkingDbContext`
(ou o script idempotente; no Postgres, troque o contexto/script).
Preserve seu `appsettings.Development.json` e `wwwroot/uploads` ao
substituir a pasta, como sempre.

**Ciclo de teste manual:** 1) com uma conta de visitante, pegue um
cupom normal logado; 2) com a conta do dono, valide o código no
balcão → a conta do visitante fica com **+10** (`GET /me/points` e
aviso na central); 3) o dono cria uma recompensa com `pointsCost: 10`;
4) o visitante pega a recompensa logado → saldo **zera**, o código
aparece em **Meus cupons** e o histórico mostra `earn +10` e
`spend 10`; 5) validar o mesmo cupom de novo responde `alreadyUsed`
sem ponto novo, e pegar recompensa deslogado responde 401.

## Reserva de mesa e vaga

O visitante **logado** pede uma reserva num local com reservas ligadas
(mesa no quiosque/bar, vaga no estacionamento), o dono **confirma ou
recusa** e os dois acompanham pelas suas áreas, com aviso na central
dos dois lados. **Sem pagamento, sinal ou multa** nesta versão: é um
pedido organizado com confirmação do dono, não uma cobrança. Reserva
exige conta de propósito (o dono precisa saber quem pediu e avisar a
decisão) — anônimo é **401**, diferente de cupom/avaliação.

**Configuração do dono** — cada local tem `reservationsEnabled`
(nasce `false`: quem nunca mexeu não aceita reserva) e
`reservationCapacity` (padrão **10**, faixa **1–200**), expostos nos
DTOs público e do dono; o DTO do dono traz também
`pendingReservationsCount` (pedidos pendentes não expirados, para o
badge). O dono ajusta em
`PUT /parking-lots/{id}/reservations/settings`
`{ "enabled": true, "capacity": 8 }` → devolve
`{ reservationsEnabled, reservationCapacity }` (campo omitido ou
capacidade fora da faixa é 400; outro dono é 404). **Desligar não
cancela pedidos existentes** — o dono continua decidindo sobre eles;
só pedidos novos param.

**Pedir** — `POST /public/parking-lots/{id}/reservations` (Bearer) com
`{ startsAtUtc, durationMinutes, partySize, phone?, note? }`:

- `startsAtUtc`: ISO 8601 UTC, **no futuro e em até 30 dias**;
- `durationMinutes`: **60, 120, 180 ou 240**;
- `partySize`: **1–20** pessoas;
- `phone` opcional: 8–20 caracteres, só dígitos, espaços e `+()-`;
- `note` opcional: até 300 caracteres.

Local inexistente/inativo/não aprovado é **404**; reservas desligadas,
dono reservando o próprio local e qualquer validação acima são
**400 `{ error }` em português**. Sucesso é **201** com o DTO da
reserva, status **`pending`**: `{ id, placeId, placeName, placeType,
startsAtUtc, endsAtUtc, durationMinutes, partySize, phone, note,
status, statusReason, visitorName, createdAtUtc }` (na visão do dono
vem também `visitorEmail`).

**Horário de funcionamento:** se o local tem `weeklyHours` cadastrado,
o **intervalo inteiro** precisa caber nele — inclusive a **virada de
madrugada** do dia anterior (sábado 18:00–02:00 aceita sábado 23:00
por 2h e domingo 01:00), o dia **24 horas** e intervalos encostados
atravessando a meia-noite; **dia fechado recusa** e terminar depois
do fechamento também (terminar exatamente no fechamento aceita). A
comparação é no fuso `America/Sao_Paulo`, onde o horário da semana
vive. **Sem horário cadastrado, qualquer horário vale.**

**Capacidade por horário:** pendentes não expiradas + confirmadas
**sobrepostas** ao intervalo consomem a capacidade do local —
**estacionamento consome `partySize` vagas** por reserva;
**quiosque/bar consome 1 mesa** por reserva (o `partySize` é só o
tamanho do grupo). Estourar é **400 "Horário lotado: ..."**. O pedido
roda em transação com **lock da linha do local** (`FOR UPDATE` no
PostgreSQL, `UPDLOCK, ROWLOCK` no SQL Server, mesmo padrão dos
cupons) e relê a contagem depois do lock: N pedidos simultâneos pela
última vaga/mesa, **só os que cabem entram** e o resto recebe o 400.

**Ciclo de vida** (`status`): `pending` → `confirmed` (dono confirma)
ou `rejected` (dono recusa, **motivo obrigatório**) ou `cancelled`
(visitante ou dono, **antes do início**; motivo do dono opcional) ou
`expired`; `confirmed` → `cancelled` (antes do início), `completed`
(dono marca que veio, **depois do início**) ou `noShow` (não
apareceu, depois do início). Transição inválida é **400** em
português. Ações do dono:
`POST /parking-lots/{id}/reservations/{reservationId}/confirm|reject|cancel|complete|no-show`
(devolve o DTO atualizado; outro dono ou reserva de outro local é
404). O visitante cancela em `POST /me/reservations/{id}/cancel`
(reserva alheia/inexistente é 404).

**Expiração preguiçosa:** pendente com início já passado vira
`expired` **ao listar e ao tentar agir** (persistido nesses dois
caminhos, sem job em segundo plano); na contagem de capacidade as
expiradas são ignoradas mesmo antes de persistir. Confirmada que
passou do horário **não** expira sozinha: o dono conclui ou marca
falta.

**Listas** — `GET /me/reservations` (visitante) e
`GET /parking-lots/{id}/reservations` (dono, com
`visitorName`/`visitorEmail`) devolvem `{ items: [...] }` na mesma
ordenação: **próximas primeiro** (pendentes/confirmadas que ainda não
terminaram — inclui a que está acontecendo agora —, início mais perto
primeiro), **depois o histórico** (início mais recente primeiro). A
lista do dono aceita `?status=` (um dos sete códigos; inválido é 400)
e `?date=YYYY-MM-DD` (dia local `America/Sao_Paulo` do início;
formato inválido é 400).

**Central de reservas do dono** — `GET /me/owner-reservations` junta
as reservas de **todos os locais ativos** da conta numa lista só
(dono com vários locais não precisa abrir local por local), **sem
trava de plano** (gerenciar reserva já feita nunca trava; a trava é
só do pedido novo e de ligar/configurar) e **sem migration**. Devolve
`{ items, pendingCount, places }`: cada item é o mesmo DTO da lista
por local, com `placeId`/`placeName`/`placeType` e
`visitorName`/`visitorEmail`; `pendingCount` é o total de pendentes
não expiradas do dono (badge) e `places: [{ id, name, type,
pendingCount }]` lista os locais ativos (nome crescente) com
pendentes por local — os dois contadores **ignoram os filtros** da
consulta. Conta sem locais/reservas devolve listas vazias e
`pendingCount: 0`; local desativado não aparece nem traz reservas
(igual às ações do dono, que respondem 404 nele). Filtros opcionais
combináveis: `placeId` (um local; de outro dono/inexistente/
desativado devolve `items` vazio sem vazar existência, id malformado
é 400), `status` (os sete códigos; inválido é 400), `period`
(padrão `upcoming`; inválido é 400) e `search` (trecho do
nome/e-mail/telefone do visitante, sem acento/caixa; telefone também
pelos dígitos puros). Períodos: `today` = início no dia de hoje em
`America/Sao_Paulo`, qualquer status (agenda do dia); `upcoming` =
ainda não terminou, início de hoje em diante (inclui hoje futuro e a
que está rolando) e status vivo (`pending`/`confirmed` — cancelada
de amanhã não é "próxima"); `past` = já terminou ou status final
(`rejected`/`cancelled`/`completed`/`noShow`/`expired`, mesmo com
início futuro); `all` = tudo. Listar expira preguiçosamente as
pendentes vencidas de todos os locais antes de filtrar/contar, como
nas outras listas. Ordenação: `today`/`upcoming` por início
crescente (pendente não fura a fila — badge e filtro de status
sinalizam), `past` por início decrescente, `all` próximas primeiro e
depois histórico; **teto de 300 itens** (contadores fora do teto).
As ações **não** foram duplicadas: confirmar/recusar/cancelar/
concluir/falta continuam em
`/parking-lots/{id}/reservations/{reservationId}/...`, e o tempo
real já empurrava `reservationChanged` para o dono na criação do
pedido (genérico e agendamento de estúdio, pós-commit, para os dois
lados) — a central só recarrega ao receber o evento.

**Avisos** (central, categoria **`reservations`**, preferência
`reservations` padrão ligada; `PUT /me/notification-preferences` com
o campo omitido **preserva**): pedido novo (`reservationNew`) e
cancelamento pelo visitante (`reservationCancelledByVisitor`) avisam
o **dono** (link `/meus-locais/{placeId}/reservas`); confirmação
(`reservationConfirmed`), recusa com motivo (`reservationRejected`) e
cancelamento pelo dono (`reservationCancelledByOwner`) avisam o
**visitante** (link `/minhas-reservas`). Textos em português com
local, data e hora (fuso de São Paulo); dedupe por reserva+tipo;
nunca para o autor da ação nem para conta bloqueada; concluir/marcar
falta não avisam.

**Métrica, admin e exportação:** pedido criado registra o evento
**`reservationRequest`** pelo servidor, na mesma transação (totais,
variação e resumo do painel ganham `reservationRequests`; o endpoint
público de eventos **recusa** esse tipo, como `couponClaim`/
`couponRedeem`). `GET /admin-api/summary` traz `pendingReservations`
(pendentes não expiradas). `GET /me/export` inclui `reservations` da
conta. Excluir a conta apaga as reservas dela em cascata; excluir o
local (com a conta do dono) apaga as reservas feitas nele.

**Seed:** reservas ligadas em **2 estacionamentos** (capacidade 10),
**2 quiosques** (8) e **2 bares** (6) de exemplo, só onde ainda
estiver desligado — rodar de novo não duplica nem muda nada, e
**nenhuma reserva fictícia** é criada (quem testar pede a dele com
outra conta; a conta demo é a dona dos exemplos e não reserva neles).

**Migration** — `20261227230308_AddReservations` (SQL Server) e
`20261227230342_AddReservations` (Postgres), com scripts idempotentes
`database/AddReservations.sql` e `database/PostgresAddReservations.sql`:
tabela `Reservations` (FK em cascata para local e conta, índices
`(ParkingLotId, Status, StartsAtUtc)`, `(UserId, StartsAtUtc)` e
`(Status, StartsAtUtc)`), `ParkingLots.ReservationsEnabled` (default
`false`) e `ParkingLots.ReservationCapacity` (default `10`) e
`Users.NotifyReservations` (default `true`). O evento
`reservationRequest` não entra em migration: é só um valor novo do
enum inteiro de `ParkingLotEvents`. Aplique como as outras:
`dotnet ef database update --project src\Parking.Infrastructure --startup-project src\Parking.Api --context SqlServerParkingDbContext`
(ou o script idempotente; no Postgres, troque o contexto/script).
Preserve seu `appsettings.Development.json` e `wwwroot/uploads` ao
substituir a pasta, como sempre, e rode o `--seed` uma vez para ligar
as reservas nos exemplos.

**Ciclo de teste manual:** 1) rode a migration e o `--seed`; 2) com
uma conta de visitante, abra um local de exemplo com reservas ligadas
e peça uma reserva para amanhã dentro do horário → nasce `pending` e
o dono (conta demo) recebe o aviso `reservationNew`; 3) como dono,
confirme em Reservas → o visitante recebe `reservationConfirmed` e a
reserva aparece confirmada em Minhas reservas; 4) peça outra e recuse
com motivo → o visitante vê o motivo no aviso e na lista; 5) tente
pedir fora do horário de funcionamento e além da capacidade → os dois
400 em português; 6) cancele uma reserva futura como visitante → o
dono é avisado.

## Tempo real (SignalR)

Atualização ao vivo para a conta logada, sem recarregar a página: hub
**SignalR** em **`/hubs/realtime`**, só empurrando eventos do servidor
para o cliente (nenhum método invocável pelo cliente, nenhum dado de
outra conta). **Sem migration** e sem configuração nova: sobe junto com
a API, nos dois providers. Preserve seu `appsettings.Development.json`
e `wwwroot/uploads` ao substituir a pasta, como sempre.

**Autenticação:** o mesmo JWT das rotas REST. Navegador não manda header
`Authorization` no WebSocket, então o cliente SignalR usa
`accessTokenFactory` e o token chega como `access_token` na query
string — aceito **somente** no caminho `/hubs/realtime` (nas rotas
REST, token em query não autentica nada; o token nunca é logado).
Anônimo ou token inválido/expirado não conecta (401 na negociação).
Ao conectar, a conta é relida do banco: **conta bloqueada ou já
excluída é abortada na conexão**, mesmo com JWT ainda válido — bloquear
tem efeito imediato também no tempo real, não só no próximo login.

**Isolamento:** cada conexão entra só no grupo privado da própria
conta (`user:{userId}`) e toda emissão é endereçada a um grupo desses.
Nenhum cliente recebe evento de outra conta; várias abas/aparelhos da
mesma conta recebem todos.

**Eventos** (nomes exatos; payload mínimo em camelCase — o front
recarrega os dados pelas rotas REST de sempre ao receber):

| Evento | Quando | Quem recebe | Payload |
|---|---|---|---|
| `notificationCreated` | Aviso novo gravado na central (todas as categorias: cupons, movimento, decisões, agenda, pontos, reservas — inclusive o `couponExpiring` preguiçoso) | A conta dona do aviso | `{ notificationId, category, title, unreadCount }` com `unreadCount` já contando o aviso novo |
| `reservationChanged` | Reserva criada ou com status mudado (`pending`, `confirmed`, `rejected`, `cancelled` por qualquer lado, `completed`, `noShow`, `expired` quando a expiração preguiçosa persiste) | Visitante **e** dono do local (sem duplicar) | `{ reservationId, placeId, status }` |
| `pointsChanged` | Saldo de pontos mudou: +10 ao validar cupom vinculado à conta; débito ao trocar recompensa | Só a conta dona do saldo | `{ balance }` (saldo novo) |

Detalhes que o front precisa saber:

- Emissão sempre **depois do commit** e **best-effort**: falha de push
  nunca desfaz nem bloqueia a ação principal. Conta offline não recebe
  — a fonte da verdade continua sendo o banco (central de avisos,
  listas de reservas, `GET /me/points`); ao reconectar, recarregue o
  contador/listas como sempre.
- `notificationCreated` respeita as preferências da central do mesmo
  jeito que o aviso: categoria desligada não gera aviso nem evento.
  `reservationChanged` e `pointsChanged` são sincronização de tela e
  **independem** da preferência de avisos.
- Recompensa já trocada (`alreadyClaimed`) e cupom anônimo validado não
  emitem `pointsChanged` (saldo não mudou). Concluir/marcar falta emite
  `reservationChanged`, embora não gere aviso na central.
- CORS: a negociação do hub a partir de `http://localhost:4200`
  funciona com a política existente (`Cors:AllowedOrigins`, lista
  fechada de origens) acrescida de `AllowCredentials` — exigência do
  SignalR quando o cliente manda credenciais; o nosso usa
  `accessTokenFactory`, sem cookies. Em produção (mesma origem atrás do
  proxy), o reverse proxy precisa repassar **`/hubs`** para a API com
  upgrade de WebSocket, igual às outras rotas.

**Limite — instância única:** sem backplane, o evento só chega em quem
está conectado **nesta** instância da API. Com uma instância só (o
desenho atual de deploy) está tudo certo; se um dia a API rodar em
várias instâncias atrás de balanceador, entra o backplane Redis
(`AddStackExchangeRedis` no `AddSignalR`, com sticky sessions ou Redis
compartilhado) — nenhum evento/payload muda, é só infraestrutura. Para
o app fechado, o canal é o Web Push, por cima da mesma central de
avisos (ver seção **Avisos push no celular (Web Push/VAPID)**).

**Como testar:** 1) suba a API (perfil http, porta 5096) e o front
(4200) e entre com uma conta de visitante; 2) em outra janela/navegador,
entre como dono e confirme uma reserva pendente do visitante → sem
recarregar, o visitante recebe `reservationChanged`
(`status: "confirmed"`) e o sino ganha o aviso
(`notificationCreated`, categoria `reservations`); 3) peça uma reserva
nova como visitante → a fila do dono atualiza sozinha; 4) valide no
balcão um cupom vinculado à conta do visitante → o saldo dela recebe
`pointsChanged` com o saldo novo (+10) e o aviso de pontos; 5) saia da
conta (ou use token inválido) → a conexão do hub é recusada.

## Avisos push no celular (Web Push/VAPID)

Aviso da central também no celular, **com o app fechado**: quem tem
conta e ativa os avisos push no aparelho recebe o mesmo aviso da
central (cupom, movimento/vagas, decisões, eventos, pontos, reservas)
como notificação do sistema, via **Web Push** com chaves **VAPID**.
É só mais um canal de entrega do mesmo aviso: a geração continua no
`NotificationService`, a preferência por categoria continua mandando
(categoria desligada não gera aviso, logo não gera push — a regra não
é duplicada no envio) e a central continua sendo a fonte da verdade
(push perdido não perde o aviso; o sino e o SignalR seguem como
sempre).

**Aplicando esta etapa:** há **migration nova nos dois providers** —
`AddPushSubscriptions` (SQL Server `20261228185027`, PostgreSQL
`20261228185040`), com scripts idempotentes
`database/AddPushSubscriptions.sql` e
`database/PostgresAddPushSubscriptions.sql`. Ela só cria a tabela
`PushSubscriptions`, sem tocar em dado existente. Preserve seu
`appsettings.Development.json` e `wwwroot/uploads` ao substituir a
pasta, como sempre, e aplique com
`dotnet ef database update --project src\Parking.Infrastructure --startup-project src\Parking.Api --context SqlServerParkingDbContext`
(PostgreSQL/Neon: troque o contexto para `PostgresParkingDbContext`;
no Render, o deploy com `Database__ApplyMigrations=true` aplica
sozinho). Pacote novo: **Lib.Net.Http.WebPush 3.3.1** na
Infrastructure (criptografia `aes128gcm`, a que Chrome, Firefox e
Safari/Apple aceitam; a biblioteca clássica WebPush 1.0.13 só faz o
`aesgcm` legado que a Apple recusa). O primeiro build depois de
atualizar restaura ele do NuGet.

**Configuração (só por ambiente, nenhuma chave no código/Git):**

| Variável | O que é |
|---|---|
| `WebPush__PublicKey` | Chave pública VAPID (base64url, 87 caracteres). Vai para o front assinar. |
| `WebPush__PrivateKey` | Chave privada VAPID (base64url, 43 caracteres). **Segredo**: só variável de ambiente — nunca no Git, no chat ou em arquivo versionado. |
| `WebPush__Subject` | Contato do servidor para o push service: `mailto:voce@exemplo.com` ou a URL `https://` do site. |

**Gerando o par VAPID (uma vez só, guarde como senha):**

```bash
npx web-push generate-vapid-keys
```

Ele imprime `Public Key:` e `Private Key:`. Cole cada uma na sua
variável — **no Render**: serviço da API → **Environment** → adicione
`WebPush__PublicKey`, `WebPush__PrivateKey` e `WebPush__Subject`
(ex.: `mailto:seu-email@exemplo.com`) → salvar (o Render redeploya
sozinho; confira no log a linha `Web Push ligado: ...`). Local, a
mesma coisa na seção `WebPush` do seu `appsettings.Development.json`
(fora do Git; o `appsettings.Development.example.json` traz os
placeholders). Não gere um par novo a cada deploy: trocar o par
invalida as assinaturas existentes (o navegador assinou com a chave
pública antiga) e todo mundo precisaria reativar os avisos no
aparelho.

**Sem as variáveis, push desligado gracioso:** a API sobe normal, o
log avisa uma vez (`Web Push desligado: ...`), o endpoint de
configuração responde `enabled: false` e o front esconde a opção —
nada quebra, os avisos seguem só na central/SignalR. É o estado de
produção até as três variáveis serem criadas no Render.
**Configuração pela metade ou inválida** (só algumas variáveis, chave
fora do formato, par pública/privada que não casa, subject que não é
`mailto:`/`https:`) faz a API **recusar a subida nomeando a variável**
problemática, sem vazar valor nenhum — mesmo desenho de `Jwt` e
`Storage`: erro de publicação aparece na hora, não vira "push não
funciona" silencioso.

**Endpoints** (Bearer, só da própria conta; sem token é 401):

- `GET /me/push-subscriptions/config` → `{ enabled, publicKey }`:
  `publicKey` é a chave pública VAPID em base64url para o
  `applicationServerKey` do `pushManager.subscribe` do front; sem
  VAPID no servidor, `{ enabled: false, publicKey: null }`.
- `POST /me/push-subscriptions` com
  `{ endpoint, keys: { p256dh, auth }, userAgent? }` → **204**.
  Upsert por endpoint: registrar de novo atualiza chaves, user-agent
  (resumido, teto de 256 caracteres) e último uso; endpoint que era
  de **outra conta passa a ser da conta atual** (troca de conta no
  mesmo aparelho não vaza aviso da conta anterior). Registrar com o
  push desligado no servidor também é 204 — a assinatura fica guardada
  e passa a valer quando as chaves forem configuradas. Teto de **20
  aparelhos por conta**: acima dele, as assinaturas mais antigas (por
  último uso) são apagadas no registro.
- `DELETE /me/push-subscriptions` com `{ endpoint }` → **204**
  idempotente: só remove se for da conta atual; de outra conta ou
  inexistente também é 204, sem confirmar existência.

Validação é **400 `{ error }` em português**: endpoint precisa ser URL
`https` absoluta sem credencial embutida e sem host local/privado (o
servidor faz POST nesse endereço ao enviar — endpoint interno seria
SSRF), `p256dh` precisa ser o ponto P-256 do navegador (65 bytes
base64url começando com `0x04`) e `auth` com tamanho sensato, tudo
como o navegador entrega.

**Envio:** logo depois que o aviso é gravado (mesmo ponto pós-commit
do SignalR, em `NotificationService.SaveAndPushAsync`), o mesmo aviso
vai para **todas as assinaturas da conta** dona dele, em paralelo
(teto de 8 envios simultâneos, timeout de 5s por envio, sem seguir
redirect e sem proxy do ambiente). Payload JSON criptografado ponta a
ponta para o navegador (o push service não lê o conteúdo):

```json
{ "title": "...", "body": "...", "url": "/minhas-reservas",
  "notificationId": "...", "category": "reservations",
  "tag": "mare-<notificationId>" }
```

`title`/`body` são os do aviso da central, `url` é a rota interna do
aviso (a `linkUrl` dele, ex.: `/local/{id}`, `/meus-cupons`) e `tag`
é uma por aviso, para um aviso não substituir o outro no aparelho.
TTL de 1 dia: aparelho desligado/sem rede por mais que isso não
recebe aviso velho (ele já está na central). Falha de push **nunca**
desfaz nem quebra a operação principal. Resposta **404/410** do push
service (desinstalou, revogou a permissão, endpoint expirou) apaga a
assinatura; qualquer outra falha mantém a assinatura e só loga
status/contagem e o id da conta — nunca endpoint completo, chaves ou
título/corpo.

**Dados:** tabela `PushSubscriptions` (`Id`, `UserId` FK em cascata,
`Endpoint` até 2048, `EndpointHash` SHA-256 único — o endpoint
completo pode passar do teto de chave de índice do SQL Server, então
busca/upsert é pelo hash —, `P256dh`, `Auth`, `UserAgent` opcional,
`CreatedAtUtc`, `LastUsedAtUtc` atualizado no registro e a cada
entrega). Excluir a conta (pela própria pessoa ou pela
administração, mesmo núcleo) apaga as assinaturas em cascata. A
exportação (`GET /me/export`) traz `pushSubscriptions` só com
**contagem e metadados** (user-agent e datas, para reconhecer o
aparelho): endpoint e chaves não vão no arquivo exportado.

**Como testar:** 1) gere o par (`npx web-push generate-vapid-keys`) e
configure as três variáveis (local no `appsettings.Development.json`
ou no Render); suba a API e confira no log `Web Push ligado: ...`;
2) no front, entre com uma conta, ative os avisos no aparelho e
aceite a permissão do navegador; 3) feche o app e provoque um aviso
(ex.: dono confirma uma reserva sua, ou a administração aprova uma
solicitação) — a notificação chega no celular e tocar nela abre a
rota do aviso; 4) desligue a categoria nas preferências e provoque
outro aviso da mesma categoria: não chega push nem entra aviso na
central; 5) remova as três variáveis e suba de novo: log
`Web Push desligado: ...`, config `enabled: false` e o resto do
sistema igual.

## Clima e condição do mar no quiosque

Condições atuais na página pública do quiosque de praia:
**`GET /public/parking-lots/{id}/weather`**, sem login. **Sem
migration**, sem mudança de modelo e sem configuração obrigatória
nova — sobe junto com a API, nos dois providers. Preserve seu
`appsettings.Development.json` e `wwwroot/uploads` ao substituir a
pasta, como sempre. Único pacote novo: `Microsoft.Extensions.Http`
(8.0.0, na Infrastructure — é o que viabiliza o `HttpClient` tipado
via `IHttpClientFactory` fora do shared framework do ASP.NET Core);
o primeiro build depois de atualizar restaura ele do NuGet.

**Quem tem clima:** só quiosque **ativo e aprovado**. Inexistente,
pendente/recusado/suspenso, desativado, estacionamento e bar
respondem o mesmo `404 { "error": "Local não encontrado." }` do
detalhe público — a rota não vaza existência nem tipo de local que
não está no ar (ou que não é quiosque).

**Resposta 200** (camelCase): `observedAtUtc` (instante da observação
da fonte, em UTC — com o cache, pode estar até ~30 min atrás),
`weather` (temperatura, sensação, umidade, `weatherCode` WMO,
`isDay`, vento e rajada), `marine` (altura/período/direção da onda e
temperatura da superfície do mar) e `source: "Open-Meteo"`. Campos
individuais podem ser `null`. Se uma fonte falhar ou não trouxer
dado, a seção dela vem `null` e a outra responde normalmente (200
parcial); as duas sem dado = `503 { "error": "Clima e mar
indisponíveis no momento." }`, para o front esconder o card sem
tratar como erro do local.

**Fonte:** [Open-Meteo](https://open-meteo.com) — Forecast
(`api.open-meteo.com/v1/forecast`) + Marine
(`marine-api.open-meteo.com/v1/marine`), variáveis `current`, sem
chave. Os dados são **CC BY 4.0: a UI exibe a atribuição "Dados:
Open-Meteo"** junto do card. Maré fica fora de propósito (a Marine só
oferece `sea_level_height_msl` modelado, com precisão costeira
limitada) e UV também (não é variável `current` confiável). A
coordenada do quiosque pode cair em terra: a Marine usa a célula
oceânica mais próxima; sem dado, `marine` vem `null`, sem erro.

**Cache e limites:** as duas chamadas vão em paralelo com timeout de
5 s cada e User-Agent `Mare-API/1.0`. A resposta fica em memória por
**grade de coordenadas arredondadas a 2 casas decimais (~1,1 km) por
30 min** — a fonte nunca recebe a coordenada exata do quiosque,
quiosques vizinhos compartilham a resposta e o limite da fonte
gratuita fica longe. Só sucesso (pelo menos uma seção com dado,
inclusive parcial) é cacheado; falha total não é, então a próxima
chamada tenta de novo. Pedidos simultâneos na mesma grade disparam
uma única rodada de chamadas. O cache é por instância (memória do
processo): reiniciar a API limpa, e várias instâncias teriam caches
separados — sem problema para dado de 30 min. Log sem coordenada,
sem URL e sem corpo de resposta (só a fonte que falhou e o tipo do
erro). No deploy, a rota já cai no `/public/*` do Caddy (e no
`Cache-Control: no-store` dele — o cache que vale é o do servidor);
no Render não há variável nova para configurar.

**Configuração opcional** (só para stub em teste ou troca de fonte;
o padrão já é o público e valor vazio volta ao padrão):
`Weather:ForecastBaseUrl` / `Weather:MarineBaseUrl` no appsettings
ou `Weather__ForecastBaseUrl` / `Weather__MarineBaseUrl` no ambiente.
URL inválida derruba só esta funcionalidade (503), nunca a API.

**Como testar:** 1) suba a API (perfil http, porta 5096); 2) pegue o
id de um quiosque aprovado na busca pública e chame
`GET /public/parking-lots/{id}/weather` — 200 com `weather` e
`marine` preenchidos (precisa de internet na máquina da API); 3)
chame de novo em seguida: mesma resposta e mesmo `observedAtUtc`
(cache); 4) o mesmo id de um estacionamento ou bar = 404; 5) sem
internet na API, quiosque em grade ainda não cacheada = 503 com a
mensagem acima.

## Noite completa

Estacionamentos perto do destino (bar, quiosque, pizzaria, café,
estúdio de beleza ou sorveteria) para deixar o carro e ir a pé:
**`GET /public/parking-lots/{id}/night-plan?radiusKm=2&limit=5`**, sem
login. **Sem migration**, sem mudança de modelo, sem variável nova e
sem pacote novo — sobe junto com a API, nos dois providers (SQL Server
e PostgreSQL). Preserve seu `appsettings.Development.json` e
`wwwroot/uploads` ao substituir a pasta, como sempre. No deploy, a
rota já cai no `/public/*` do Caddy e no Render não há nada para
configurar.

**Destino:** bar, quiosque de praia, pizzaria, café, estúdio de beleza ou
sorveteria **ativo e aprovado**.
Inexistente, pendente/recusado/suspenso ou desativado responde o
mesmo `404 { "error": "Local não encontrado." }` do detalhe público,
sem vazar existência nem estado. Destino **estacionamento** ativo e
aprovado é `400` em português — decisão de produto: a Noite completa
parte de um destino e sugere onde estacionar, então partir de um
estacionamento não faz sentido no fluxo (estacionamento fora do ar
continua 404 genérico, como qualquer local não público).

**Parâmetros:** `radiusKm` é o raio a partir das coordenadas do
destino (padrão 2, válido de 0.2 a 10) e `limit` é o máximo de
sugestões (padrão 5, válido de 1 a 10). Fora da faixa — ou malformado,
tipo `radiusKm=abc`/`limit=2.5` — é `400` em português
(`{ "error": "..." }`), recusado antes de olhar o destino.

**Resposta 200** (camelCase): `destination` (DTO público de sempre do
destino, com `distanceKm` null), `generatedAtUtc` (instante em
que o plano foi montado, UTC — aberto agora, vagas e cupom são o
retrato desse instante), `radiusKm` (o raio efetivamente usado) e
`suggestions[]`, cada uma com:

- `place` — DTO público de sempre do estacionamento (sem `OwnerId`
  nem dado pessoal), com `distanceKm` até o destino;
- `distanceKm` — distância em linha reta (haversine) até o destino,
  em km com 3 casas, igual ao `distanceKm` dentro de `place`;
- `walkingMinutes` — **estimativa** de caminhada: linha reta × 1,3
  (o trajeto real pela rua é mais longo que a reta), a 5 km/h,
  arredondado para cima, mínimo 1. Não é rota calculada; a UI rotula
  como estimativa (ex.: "~6 min a pé (estimativa)");
- `reasons` — só os códigos aplicáveis, sempre nesta ordem:
  `nearby` (sempre — está dentro do raio), `spotsAvailable`
  (disponibilidade conhecida e vaga livre: `totalSpots > 0` e
  `availableSpots > 0`), `openNow` (`isOpenNow === true` pelo horário
  cadastrado, fuso America/Sao_Paulo), `coupon` (`hasCoupon`: cupom
  pegável agora — campanha ativa, na janela e não esgotada) e
  `reservation` (`reservationsEnabled`).

**Quem entra:** só estacionamentos ativos e aprovados dentro do raio,
excluindo o próprio destino. Fechado agora, lotado ou sem dado
**não é escondido**: aparece com o estado honesto no DTO
(`isOpenNow`/`availability`), só ranqueia pior e não ganha o código
correspondente. Disponibilidade nunca é inventada: `totalSpots` 0 é
"sem dado" (o dono não informou; `availableSpots` é forçado a 0 nesse
caso), diferente de lotado conhecido (`totalSpots > 0` e
`availableSpots` 0) — sem dado, sem `spotsAvailable`.

**Ranking:** pontuação, maior primeiro. Aberto agora conhecido vale
40 (horário não informado, 15; fechado conhecido, 0) e vaga conhecida
livre vale 40 (sem dado, 15; lotado conhecido, 0). Cupom pegável soma
4 e reserva ligada soma 3 — empurrão/desempate: passa um
estacionamento no mesmo estado até ~270 m mais perto, não esconde um
muito mais perto. A distância desconta **15 pontos por km**, então
pesa forte: entre iguais o mais perto ganha sempre, e um aberto com
vaga a 2 km (50 pontos) ainda passa um sem nenhum dado colado no
destino (30 pontos), mas não um aberto com vaga mais perto. Empate de
pontuação cai para menor distância, cupom, reserva, nome e id (ordem
estável entre chamadas).

Por dentro é um serviço fino (`NightPlanService`) compondo o que já
existe — detalhe público para o destino e busca pública
(`type=parking` + coordenadas do destino + raio) para as sugestões —
sem duplicar regra de aberto agora, cupom pegável ou disponibilidade.

**Como testar:** 1) suba a API (perfil http, porta 5096); 2) pegue o
id de um destino aprovado na busca pública e chame
`GET /public/parking-lots/{id}/night-plan` — 200 com `destination`,
`radiusKm: 2` e até 5 sugestões ranqueadas, cada uma com
`distanceKm`, `walkingMinutes` e `reasons`; 3)
`?radiusKm=0.5&limit=3` recorta raio e quantidade, e
`?radiusKm=20` ou `?limit=0` é 400 em português; 4) o id de um
estacionamento aprovado é 400 dizendo que a Noite completa não parte de
estacionamento; 5) id inexistente ou de local pendente é o 404
genérico de sempre.


## Pizzarias, cafés e estúdios de beleza

Etapa de 28/12/2026: três tipos novos na mesma base — `"pizzeria"`
(pizzaria), `"cafe"` (café) e `"beautyStudio"` (estúdio de beleza) —
com o comportamento de bar/quiosque (ver **Tipos de local**):
`description`, `priceLevel`, `liveStatus`, `tags`, cardápio (no estúdio,
lista de serviços na mesma estrutura de categorias/itens), agenda,
cupons/pontos e reserva de mesa (no estúdio, de horário; mesma mecânica
e capacidade por local). Sem vagas nem preço por hora — `priceTable`/
vagas enviados são ignorados e `PATCH .../availability` é 400. O tipo
continua imutável na edição, a busca pública filtra por `type` com os
valores novos, a **Noite completa** aceita os três como destino e
**clima/mar** continua só no quiosque (`404` nos três). A solicitação
de acesso de dono (`placeType`) também aceita os tipos novos.

**Comodidades novas** (bits novos no fim do enum `Amenities`, sem
renumerar): `delivery`, `allYouCanEat` (rodízio) e `woodFiredOven`
(forno a lenha) na pizzaria; `remoteWork` (trabalho remoto) no café,
reusando `wifi` e `petFriendly`; `onlineBooking` (agendamento online) e
`onSiteParking` (estacionamento no local) no estúdio, reusando
`accessible`. Conjuntos válidos completos por tipo na seção **Tipos de
local**; código de outro tipo é 400 nomeando o código, como sempre.

**Sem migration**: o tipo já é gravado como texto (coluna `Type`,
`varchar(20)` — `"beautyStudio"` cabe) e as comodidades como `int` de
flags, então nenhum dos dois providers muda de schema
(`dotnet ef migrations has-pending-model-changes` limpo nos dois).
Nenhuma variável de ambiente nem pacote novo. Preserve seu
`appsettings.Development.json` e `wwwroot/uploads` ao substituir a
pasta, como sempre; no Render/Neon é só o deploy do código.

**Seed**: 2 pizzarias, 2 cafés e 2 estúdios fictícios novos (30 locais
no total), aprovados, do dono demo, sem telefone real, com horários,
comodidades, cardápio/serviços, agenda, cupom no primeiro de cada tipo
e reservas ligadas (capacidades 8/6/4). Idempotente como sempre: quem
já tinha o seed ganha só os 6 novos; rodar de novo não cria nada.

**Como testar:** 1) suba a API (perfil http, porta 5096) e rode o seed
em Development; 2) `GET /public/parking-lots?type=pizzeria` (idem
`cafe`/`beautyStudio`) devolve os exemplos, e
`?amenities=delivery`/`remoteWork`/`onlineBooking` filtra; 3) crie uma
pizzaria/café/estúdio na área do dono com as comodidades do tipo,
aprove e confira detalhe, cardápio/serviços, cupom e reserva;
4) `GET /public/parking-lots/{id}/night-plan` num dos três devolve os
estacionamentos perto, e `/weather` nos três é 404; 5) editar trocando
o `type` é 400.

## Preço e vagas desconhecidos (29/12/2026)

Primeira hora zerada é preço desconhecido (cadastro sem fonte do
dado), não grátis: na ordenação por preço (`sort=priceAsc/priceDesc`)
o estacionamento sem primeira hora conhecida vai por último nos dois
sentidos, igual à faixa ausente dos demais tipos. O filtro
`onlyAvailable` continua exigindo vaga confirmada
(`availableSpots > 0`), então vagas desconhecidas (`totalSpots = 0`)
ficam fora dele sem serem tratadas como lotadas; a Noite completa já
ranqueava desconhecido entre disponível e lotado. Sem migration e
sem variável nova. Publicação: preservar
`appsettings.Development.json`, `wwwroot/uploads` e `.gitignore`,
commit/push no repositório do backend (e do front, que exibe
"Vagas não informadas"/só preços conhecidos).

## Sorveterias e aba "Comer e beber" (29/12/2026)

Etapa de 29/12/2026: tipo novo `"iceCreamShop"` (sorveteria) na mesma
base, com o comportamento de bar/café (ver **Tipos de local**):
`description`, `priceLevel`, `liveStatus`, `tags`, cardápio, agenda,
cupons/pontos e reserva de mesa (mensagens dizem "mesa"). Sem vagas nem
preço por hora — `priceTable`/vagas enviados são ignorados e
`PATCH .../availability` é 400. O tipo é imutável na edição, a **Noite
completa** aceita sorveteria como destino, **clima/mar** continua só no
quiosque (`404` na sorveteria) e a solicitação de acesso de dono
(`placeType`) também aceita `"iceCreamShop"`.

**Comodidades novas** (bits novos no fim do enum `Amenities`, sem
renumerar): `selfService` (self-service por peso) e `acai` (açaí), só na
sorveteria. Conjunto válido da sorveteria: `selfService`, `acai`,
`delivery`, `outdoorArea`, `petFriendly`, `kidsArea`, `accessible`,
`wifi`, `pix`, `creditCard`; código de outro tipo é 400 nomeando o
código, como sempre. Os rótulos em português são do front.

**Busca com vários tipos**: o parâmetro `type` da busca pública continua
aceitando um tipo só (`type=bar`) e passa a aceitar também **lista
separada por vírgula com lógica OU** entre tipos — ex.:
`GET /public/parking-lots?type=bar,pizzeria,cafe,iceCreamShop` devolve
bares, pizzarias, cafés e sorveterias (é a aba "Comer e beber" do front),
excluindo estacionamentos, quiosques e estúdios. Omitido, vazio ou
`all` (sozinho) continua sendo todos os tipos; espaços nas pontas de
cada item são tolerados, duplicados são deduplicados e qualquer item
inválido ou vazio na lista (ex.: `type=bar,,cafe`, `type=bar,xyz`) é
`400 { "error": "..." }` em português. O filtro multi-tipo existe só na
busca pública: administração, métricas e `by-ids` não filtram por tipo
(listam/recortam por outros critérios) e já reconhecem a sorveteria
pelo `type` dos DTOs; a Noite completa recorta estacionamentos como
sempre.

**Sem migration**: o tipo já é gravado como texto (coluna `Type`,
`varchar(20)` — `"iceCreamShop"` cabe) e as comodidades como `int` de
flags, então nenhum dos dois providers muda de schema
(`dotnet ef migrations has-pending-model-changes` limpo nos dois).
Nenhuma variável de ambiente nem pacote novo. Preserve seu
`appsettings.Development.json`, `wwwroot/uploads` e `.gitignore` ao
substituir a pasta, como sempre; no Render/Neon é só o deploy do código
(commit/push nos dois repositórios, backend e front).

**Seed**: 2 sorveterias fictícias novas (32 locais no total), aprovadas,
do dono demo, sem telefone real, com horários, comodidades (incl.
`selfService`/`acai`), cardápio, agenda, cupom na primeira ("Segunda
bola grátis") e reservas ligadas (capacidade 6 mesas). Idempotente como
sempre: quem já tinha o seed ganha só as 2 novas; rodar de novo não cria
nada.

**Como testar:** 1) suba a API (perfil http, porta 5096) e rode o seed
em Development; 2) `GET /public/parking-lots?type=iceCreamShop` devolve
as 2 sorveterias de exemplo, `?type=bar,pizzeria,cafe,iceCreamShop`
devolve os quatro tipos (sem estacionamento/quiosque/estúdio),
`?type=bar` continua só bares e `?type=bar,xyz` é 400; 3)
`?amenities=selfService`/`acai` filtra; 4) crie uma sorveteria na área
do dono com as comodidades do tipo, aprove e confira detalhe, cardápio,
cupom e reserva de mesa; 5) `GET /public/parking-lots/{id}/night-plan`
na sorveteria devolve os estacionamentos perto, e `/weather` nela é
404; 6) editar trocando o `type` é 400.

## Avisos ao administrador (29/12/2026)

A administração agora é **notificada na hora** quando algo entra na
fila dela, pela mesma central de avisos (sino + SignalR + Web Push,
sem canal novo): solicitação de dono nova e local aguardando
aprovação não dependem mais de abrir o painel `/admin` para serem
vistos.

**Tipos novos** (categoria nova `admin`):

- `adminOwnerRequest` — nasce quando uma solicitação de acesso de
  dono é criada: cadastro como dono (`POST /auth/register` com
  `accountType: "owner"`), visitante pedindo depois
  (`POST /me/owner-request`) e reenvio após recusa (mesma rota).
  Título/corpo citam solicitante, estabelecimento, tipo e cidade
  ("Nova solicitação de dono: Bar da Maria" / "Maria Dona solicitou
  acesso de dono para Bar da Maria (bar, Santos)…"). `linkUrl`:
  `/admin?aba=owners`; `placeId` nulo.
- `adminPlacePending` — nasce quando um local entra na fila de
  aprovação: cadastro novo (`POST /parking-lots`, nasce `pending`) e
  reenvio de local recusado (`POST /parking-lots/{id}/submit-review`,
  texto "Local reenviado para aprovação: …"). Título/corpo citam nome
  e tipo do local e o dono. `linkUrl`: `/admin?aba=queue`;
  `placeId` é o local.

**Quem recebe** — cada conta cujo e-mail está em `Admin:Emails`
(servidor; caixa/espaços da lista são ignorados), com a preferência
`admin` ligada e não bloqueada. **O autor da ação nunca se
autonotifica**: se um admin cadastra um local, ele não recebe e
outro admin recebe. Não-admin nunca recebe aviso `admin`, mesmo com
a preferência ligada (ela existe para toda conta, mas só dispara
para admin). A geração roda **depois do commit** da operação
principal, pelo mesmo ponto único dos outros avisos
(`NotificationService.SaveAndPushAsync`): grava na central, empurra
`notificationCreated` pelo SignalR e entrega por Web Push para as
assinaturas da conta, sem filtro por tipo/categoria — falha de
SignalR/push é best-effort (só log) e nunca desfaz cadastro, pedido
ou local criado.

**Dedupe** — chave por conta+evento com o carimbo do envio
(`adminOwnerRequest:{userId}:{OwnerRequestedAtUtc}` /
`adminPlacePending:{placeId}:{SubmittedAtUtc}`) no índice único de
sempre: gerar de novo para o mesmo envio não duplica, e **reenvio
novo** (solicitação após recusa, local após recusa) carimba de novo
e gera aviso novo.

**Preferência nova** — `admin` (bool, nasce `true`) em
`GET/PUT /me/notification-preferences` e na exportação
(`notificationPreferences.admin`). No PUT, omitido/`null`
**preserva** o valor atual, mesmo padrão de
`events`/`points`/`reservations` (cliente antigo não desliga sem
querer). Desligada, não gera aviso admin novo (logo, nem SignalR
nem push dele).

**Seed** — não gera spam: o seed grava direto no banco com os
exemplos já aprovados e a conta demo aprovada, sem passar pelos
fluxos que geram aviso.

**Migration** — sim, nos dois providers: `20261229172352_AddAdminNotifications`
(SQL Server) e `20261229172419_AddAdminNotifications` (Postgres),
com scripts idempotentes `database/AddAdminNotifications.sql` e
`database/PostgresAddAdminNotifications.sql`. É só a coluna nova
`Users.NotifyAdmin` (`bit`/`boolean`, `NOT NULL`, default `true` —
contas existentes entram recebendo). Nenhuma variável de ambiente
nem pacote novo. Aplique como as outras:
`dotnet ef database update --project src\Parking.Infrastructure --startup-project src\Parking.Api --context SqlServerParkingDbContext`
(ou o script idempotente; no Postgres/Render-Neon, troque o
contexto/script — no combo gratuito, `Database__ApplyMigrations`
aplica na subida, como sempre). Preserve seu
`appsettings.Development.json`, `wwwroot/uploads` e `.gitignore` ao
substituir a pasta.

**Como testar:** 1) com seu e-mail em `Admin:Emails`, suba a API e
aplique a migration; 2) cadastre uma conta nova como dono (outro
e-mail) — seu sino ganha "Nova solicitação de dono: …" na hora
(app aberto) e o push chega com o app fechado, se ativado; tocar
leva a `/admin?aba=owners`; 3) aprove o dono, cadastre um local com
ele — chega "Novo local aguardando aprovação: …" levando a
`/admin?aba=queue`; 4) recuse o local e reenvie pelo dono — chega
um aviso novo de reenvio; 5) cadastre um local com a sua própria
conta admin — você **não** recebe aviso dele; 6) desligue a
preferência `admin` nas suas preferências de aviso e repita o
passo 2 com outra conta — nenhum aviso novo.

## Aprovar todos no painel admin (29/12/2026)

Aprovação em massa das duas filas, para lote grande não precisar de
um clique por item (nem UPDATE direto no banco, que não avisa
ninguém):

- `POST /admin-api/places/approve-all` — aprova os locais `pending`
  ativos mais antigos.
- `POST /admin-api/owner-requests/approve-all` — aprova as
  solicitações de dono `pending` mais antigas.

Só admin (não-admin 403, anônimo 401). **Teto de 200 por chamada**;
se a fila for maior, aprove de novo — a resposta
`{ approvedCount, failedCount, remainingCount, message }` diz
quantos entraram, quantos falharam (continuam na fila, com
`LogError` do id) e quantos restam (recontado no banco ao fim).
Fila vazia responde 200 com contadores zerados. Cada aprovação
individual gera o aviso de decisão de sempre (central + SignalR/
push + e-mail), best-effort: falha de aviso não desfaz a aprovação;
falha ao gravar um item não derruba os demais. Fica log de auditoria
de cada chamada (admin, quantos, quando, falhas, restantes).

**Sem migration**, sem variável nova. Preserve seu
`appsettings.Development.json`, `wwwroot/uploads`, `.gitignore` e
`render.yaml` ao substituir a pasta; commit/push no repositório do
backend (e do front). Teste: cadastre 2–3 locais/solicitações,
clique em **Aprovar todos** na aba da fila e confira a contagem, a
fila vazia e o aviso chegando para cada dono.

## Planos da Maré (gating de recursos) (29/12/2026)

Trava de recursos por **conta** do dono (não por local), no servidor.
Sem pagamento online nesta etapa: quem atribui plano pago é a
administração, manualmente (a página `/planos` do front mostra os
preços e o contato; a ativação continua manual pela equipe).

| Plano | Código | Preço | Libera |
|---|---|---|---|
| Essencial | `essential` | grátis | Mapa/busca, foto, horário, cardápio/serviços, movimento, avaliações — sem trava |
| Plus | `plus` | R$ 29,90/mês por local | Essencial + cupons, agenda de eventos, reservas |
| Pro | `pro` | R$ 49,90/mês por local | Plus + pontos/recompensas, câmeras, métricas do dono, avisos de marketing para quem favoritou (`pushMarketing`), agenda de verdade do estúdio de beleza (`studioBooking`) |
| Multi | `multi` | R$ 99,90/mês por conta | Recursos do Pro em até 10 locais da conta |

O teto de 10 locais do Multi é **comercial** (acima disso, contato
com a equipe): não há bloqueio técnico de criação de local, para não
quebrar contas existentes com muitos locais. Visitante continua
grátis para sempre e conta nova/existente nasce `essential`.

**Modelo e migration**: `Users.Plan` (texto com o código da API,
default `essential`) + `Users.PlanExpiresAtUtc` (nullable; null =
sem validade). Migration **`AddUserPlan`** nos dois providers (SQL
Server `20261229195050`, PostgreSQL `20261229195133`; scripts
idempotentes `database/AddUserPlan.sql` e
`database/PostgresAddUserPlan.sql`) — roda na subida no Render como
as outras. Plano com validade vencida vale como `essential` na hora
de conferir o recurso (o registro do plano/validade continua no
banco, para a administração renovar). Conta administradora
(`Admin:Emails`) pode tudo, independente do plano gravado. A conta
demo do seed fica `multi` sem validade, para os exemplos locais
funcionarem sem a trava barrar a demonstração.

**Grandfather (conteúdo já criado continua válido/visível)**: a trava
é em **criar/editar/ativar** recurso novo e em **acessar** métricas —
nunca em usar o que já existe. Cupom antigo continua pegável pelo
visitante e validável pelo dono até expirar; evento/agenda existente
continua público; reserva já feita continua gerenciável
(confirmar/recusar/cancelar/concluir/falta); câmera já publicada
continua visível. Pausar campanha, desligar reservas, excluir
campanha/evento/câmera e reordenar câmeras são sempre permitidos. A
única exceção é **pedido novo de reserva**: exige dono Plus ou
acima, mesmo que o local já tivesse reservas ligadas antes (as
pendentes/confirmadas existentes o dono gerencia normalmente).
Métricas: o registro público de eventos continua acontecendo sem
plano — o que trava é abrir o painel; ao assinar, o histórico está
lá.

**Endpoints travados** (403 `{ "error": "Este recurso faz parte do
plano Plus da Maré. Veja os planos para liberar." }`, com o nome do
plano mínimo correto — Plus ou Pro):

- Plus ou acima: criar/editar/ativar campanha de cupom, criar/editar
  evento da agenda, ligar/configurar reservas do local e pedido novo
  de reserva do visitante (conferido no plano do **dono** do local).
- Pro/Multi: campanha com `pointsCost` (recompensa de pontos) ao
  criar/editar/ativar, criar/editar câmera (inclusive publicar),
  métricas do dono (por local e resumo).
- Avisos de marketing (`pushMarketing`, Pro/Multi): a **geração** dos
  avisos `placeQuiet`, `spotsAvailable`, `couponNew` e
  `placeEventNew` para quem favoritou só acontece se o dono tiver o
  recurso — dono Plus cria cupom/evento normalmente, mas o aviso a
  quem favoritou não nasce (central e push são o mesmo ponto de
  geração). Avisos transacionais (reserva, pontos ganhos, decisões,
  administração) e o lembrete de cupom vencendo do próprio visitante
  não são marketing e continuam como sempre.

**DTOs**: perfil (`GET /me`, respostas do `PATCH /me` e do
`POST /me/owner-request`, login/cadastro e exportação de dados)
ganha `plan` (código **efetivo** — vencido já vem `essential`; admin
vem `multi`), `planExpiresAtUtc` (validade gravada, nullable; admin
vem null) e `planFeatures` `{ coupons, events, reservations,
points, cameras, metrics, pushMarketing, studioBooking }` booleanos efetivos
(admin = tudo true). O front usa `planFeatures` para os cadeados e
`plan` para exibir; quem decide de verdade é o servidor.

**Como a administração atribui**: `GET /admin-api/users` expõe
`plan`/`planExpiresAtUtc` **gravados** (o que foi atribuído, mesmo
vencido, para dar para renovar) e
`PUT /admin-api/users/{id}/plan` com `{ "plan": "plus",
"planExpiresAtUtc": "2027-01-31T00:00:00Z" }` troca o plano (validade
omitida/null = sem prazo; validade no passado encerra o plano pago
de imediato). Só admin (não-admin 403, anônimo 401), código inválido
é 400 em português, a troca vale na hora (a trava lê o plano do
banco a cada operação, sem precisar de token novo) e fica registro
de auditoria no log do servidor (quem trocou, de quem, de qual
plano/validade para qual, quando).

Preserve seu `appsettings.Development.json`, `wwwroot/uploads`,
`.gitignore` e `render.yaml` ao substituir a pasta; commit/push nos
dois repositórios (a migration roda na subida no Render). Teste: com
uma conta dona `essential`, tente criar cupom/evento, ligar reservas,
cadastrar câmera e abrir métricas (403 nomeando Plus/Pro); atribua
`plus` pelo painel/`PUT` e confira cupom/evento/reserva liberados e
câmera/métricas ainda barrados; atribua `pro` e confira tudo
liberado; ponha validade no passado e confira a volta ao Essencial
sem o conteúdo antigo sumir.


## Edição de qualquer local pelo admin (30/12/2026)

Pedido do Claudio: alterar locais de outra conta (ex.: os cadastrados
pela Equipe Maré) com a própria conta administradora, sem precisar da
senha do dono. **Sem migration** e sem variável nova.

- `PUT /admin-api/places/{id}` — mesmo payload
  (`UpsertParkingLotRequest`) e **mesmas validações** da edição do dono
  (`PUT /parking-lots/{id}`): o núcleo é compartilhado
  (`ParkingLotService.UpdateLotAsync`), então tipo imutável,
  comodidades por tipo, horários estruturados e preço/vagas
  desconhecidos (0 = não informado) se comportam igual nos dois
  caminhos. Só admin (`Admin:Emails`): não-admin 403, anônimo 401,
  local inexistente/inativo 404. Dono comum continua sem editar local
  alheio pela rota dele (404, sem confirmar existência).
- **Não muda o dono, não muda o status de aprovação** (aprovado segue
  no ar, `pending` segue na fila, recusado/suspenso idem) e **não gera
  aviso** de local novo nem de decisão para o dono. Fica **auditoria
  no log** estruturado (admin id/e-mail, local id/nome, dono id,
  quando, status inalterado).
- **Galeria incluída**, espelhando as rotas do dono:
  `POST /admin-api/places/{id}/photos` (multipart `files`),
  `DELETE .../photos/{photoId}`, `PUT .../photos/order` e o atalho
  legado de capa `POST`/`DELETE .../photo` — mesmas regras (até 8
  fotos, JPEG/PNG/WebP até 5 MB, tudo-ou-nada) e auditoria no log.
  Respostas no DTO da administração (`AdminPlaceResponse`, com o
  local completo aninhado em `place` + dono).
- **Fora do escopo**: cardápio/serviços, cupons, eventos, câmeras e
  reservas de terceiros continuam só do dono; a administração edita
  os dados do local e a galeria.

Preserve seu `appsettings.Development.json`, `wwwroot/uploads`,
`.gitignore` e `render.yaml` ao substituir a pasta; commit/push nos
dois repositórios (sem migration para rodar). Teste no ar: no painel
`/admin` aba **Locais**, botão **Editar** num local de outro dono,
alterar e salvar — volta à lista com toast, dono e status intactos.

## Agenda de verdade para estúdios de beleza (30/12/2026)

Só `beautyStudio` muda: o estúdio deixa de usar a reserva genérica
(capacidade por horário) e ganha **agenda por serviço e
profissional**, com grade de horários livres de verdade. Os demais
tipos seguem intactos (reserva genérica Plus, como sempre).
Administração **não** gerencia agenda de terceiro (sem rota admin;
admin na rota do dono é 404, como outro dono qualquer).

**Desenho**

- **Serviço com duração**: `MenuItem.durationMinutes` (5–480, padrão
  30; omitido na criação = 30, omitido na edição preserva; itens
  existentes migram para 30). Vale para qualquer tipo como
  informação do cardápio; no estúdio é o tempo que o agendamento
  ocupa. `MenuItemResponse` e os requests de criar/editar item
  ganham o campo.
- **Profissionais** (`StudioProfessional`, teto 20/local): nome
  2–80, `photoUrl` nullable (upload é etapa futura, nasce null),
  ativo/inativo, `sortOrder` sem buracos. Serviços que atende via
  join `StudioProfessionalService` — **lista vazia = atende todos**.
  Jornada semanal própria (`StudioProfessionalWorkingHour`, 0 ou 7
  dias; fechado/24h/virada como o horário do local) — **sem jornada
  = segue o funcionamento do local**.
- **Bloqueios** (`StudioTimeBlock`, teto 200/local):
  `professionalId` null = estúdio inteiro; intervalo UTC com fim
  depois do início; motivo opcional até 200. Bloqueio não cancela
  agendamento já feito, só impede horário novo sobreposto.
- **Configuração no local**: `studioBookingEnabled` (padrão false),
  `studioAutoConfirm` (padrão true), `studioSlotStepMinutes`
  (padrão 30; válido 5/10/15/20/30/60) e `studioMinLeadMinutes`
  (padrão 60; 0–10080), pelo mesmo
  `PUT /parking-lots/{id}/reservations/settings` (campos opcionais,
  omitido preserva; resposta ganha os quatro).
- **Agendamento** é uma `Reservation` com `serviceId`/
  `professionalId` (FK `SET NULL` no PostgreSQL; no SQL Server a FK é
  Restrict — multiple cascade paths — e a Application desvincula
  antes de excluir, com o mesmo efeito visível) + **snapshots**
  `serviceName`/`serviceDurationMinutes`/`servicePrice`/
  `professionalName`: editar/excluir serviço ou profissional depois
  não reescreve o histórico. Duração = duração do serviço (fora da
  lista genérica 60–240), `partySize` sempre 1. `ReservationResponse`
  ganha os seis campos (null na genérica) e `CreateReservationRequest`
  ganha `serviceId`/`professionalId` opcionais.

**Grade de horários** (`StudioSlotCalculator`, sem banco): intervalo
válido = funcionamento do local ∩ jornada do profissional
(profissional sem jornada usa o local; local sem horário e
profissional com jornada usa a jornada; **os dois sem horário = sem
slots**, `noHours` honesto — nunca inventa horário). Passo a partir
da abertura de cada intervalo válido fundido (sobrepostos/encostados
fundem antes, então a virada de madrugada não reinicia o passo na
meia-noite), duração inteira dentro do intervalo, bloqueios e
ocupados (pendente não expirado/confirmado do profissional) removem,
antecedência mínima aplicada, dia = dia local America/Sao_Paulo do
**início** do slot (virada aparece no dia em que começa, sem
duplicar). Sem `professionalId`, um slot por início com o
profissional livre de menor `sortOrder`.

**Plano Pro, e por quê**: a reserva genérica (mesa/vaga por
capacidade) continua Plus. A agenda é outro nível de produto —
profissionais, jornada, bloqueios, grade, confirmação automática e
remarcação substituem a agenda de papel do estúdio — então entra no
Pro/Multi como `PlanFeature.StudioBooking` (`planFeatures.studioBooking`,
admin tudo true). **Grandfather** no mesmo desenho dos outros
recursos: criar/editar/ativar profissional, jornada e bloqueio exige
Pro; **listar, desativar e excluir é sempre permitido**, desligar a
agenda idem, e agendamento já feito continua gerenciável
(confirmar/recusar/cancelar/concluir/falta/remarcar) mesmo se o dono
cair de plano. Agendamento **novo** exige dono Pro (403 nomeando o
Pro), como o pedido novo de reserva exige Plus. Configurar
passo/antecedência/confirmação automática **com a agenda ligada**
exige Pro; pré-configurar com ela desligada é livre. Na trava
genérica, manter reservas ligadas sem mudar nada deixou de barrar
(só ligar/reconfigurar exige Plus) — é o que permite ao dono que
caiu de plano desligar a agenda no mesmo PUT sem a trava genérica
bloquear.

**Rotas do dono** (posse: outro dono 404; não-estúdio 400 pt-BR):
`GET/POST /parking-lots/{id}/studio-professionals`,
`PUT/DELETE .../studio-professionals/{pid}`,
`PUT .../studio-professionals/{pid}/working-hours` (`days: []` limpa
ou 7 dias únicos; filhos novos via DbSet),
`GET/POST /parking-lots/{id}/studio-blocks`,
`DELETE .../studio-blocks/{blockId}` e
`POST /parking-lots/{id}/reservations/{rid}/reschedule`
(`{ startsAtUtc, professionalId? }` — só agendamento de estúdio
pendente/confirmado futuro; valida slot livre excluindo ele mesmo e
profissional que atende o serviço; lock do local; avisa o cliente
com tipo próprio `reservationRescheduled`, dedupe por reserva +
horário novo; antecedência mínima não se aplica à remarcação do
dono, grade/bloqueio/ocupação sim).

**Rotas públicas**: `GET /public/parking-lots/{id}/studio-booking`
(só estúdio público, senão 404) devolve `{ placeId, enabled,
autoConfirm, slotStepMinutes, minLeadMinutes, maxAdvanceDays: 30,
services (só disponíveis), professionals (só ativos),
unavailableReason }` — `enabled` só quando dá para agendar de
verdade (reservas + agenda ligadas, dono Pro, serviço, profissional
e horário resolvível); senão o motivo é `disabled` → `plan` →
`noServices` → `noProfessionals` → `noHours`, nessa ordem.
`GET .../studio-booking/slots?serviceId=&professionalId=&date=YYYY-MM-DD`
devolve a grade do dia (erros 400 pt-BR: agenda indisponível,
serviço/profissional inválido, data passada ou além de 30 dias).
O agendamento vai pelo `POST /public/parking-lots/{id}/reservations`
existente: **com `serviceId`** vira agendamento (exige estúdio,
agenda ligada + dono Pro, serviço disponível do local, profissional
ativo que atende ou qualquer um livre, início futuro ≥ antecedência
e ≤ 30 dias, slot da grade sem bloqueio/sobreposição; lock da linha
do local + reconferência completa na transação — N pedidos
simultâneos pelo mesmo slot, só um entra; `confirmed` se
`autoConfirm`, senão `pending`; métrica `reservationRequest`).
Estúdio com agenda ligada e **sem** `serviceId` é 400 pedindo para
escolher o serviço (não cai na genérica). Avisos reusam a central:
dono recebe `reservationNew` (com serviço/profissional no texto) e
cliente recebe `reservationConfirmed` quando nasce confirmado —
tipos e dedupes existentes, sem duplicar. Cancelamentos existentes
liberam o slot naturalmente.

**Lembrete antes do horário**: preguiçoso e limpo, sem job novo —
`reservationReminder` nasce ao listar/contar avisos (o polling do
sino dispara, mesmo desenho do `couponExpiring`) para agendamento
**confirmado** começando nas próximas 24 horas, dedupe por reserva +
horário de início (remarcar gera lembrete novo), respeitando a
preferência de reservas e indo para central + SignalR + push pelo
mesmo `SaveAndPushAsync`. Limite honesto: quem não abre o app nem
tem push ativo só vê o lembrete quando voltar; lembrete garantido
com app fechado pediria job em segundo plano (etapa futura, se
fizer falta).

**Migration**: **`AddStudioBooking`** nos dois providers (SQL Server
`20261230172407`, PostgreSQL `20261230172436`; scripts idempotentes
`database/AddStudioBooking.sql` e
`database/PostgresAddStudioBooking.sql`) — cria
`StudioProfessionals`, `StudioProfessionalServices`,
`StudioProfessionalWorkingHours` e `StudioTimeBlocks`, adiciona
`MenuItems.DurationMinutes` (default 30), os quatro campos de agenda
em `ParkingLots` (defaults desligada/true/30/60) e
`serviceId`/`professionalId` + snapshots em `Reservations`. Sem
variável nova; roda na subida no Render como as outras.

**Seed demo** (só Development, idempotente): o primeiro estúdio
("Estúdio Beleza Serena Exemplo") ganha os serviços já com duração
(corte 60, manicure 45, coloração 120...), 2 profissionais — Marina
(atende todos, jornada seg–sex 09:00–18:00 e sábado 09:00–13:00) e
Juliana (só unhas/sobrancelhas, sem jornada própria) — e agenda
ligada com confirmação automática. Só onde ainda não houver
profissional nenhum: rodar de novo não duplica nem religa o que o
dono desligou. Conta demo já é `multi`.

**Fora de escopo nesta etapa**: upload de foto de profissional
(campo existe, nasce null), lembrete garantido com app fechado (job
em segundo plano), agenda gerenciada pela administração, pagamento/
sinal do agendamento e reorder de profissionais por arrastar
(`sortOrder` é a ordem de criação, renumerada na exclusão).

Preserve seu `appsettings.Development.json`, `wwwroot/uploads`,
`.gitignore` e `render.yaml` ao substituir a pasta; commit/push nos
dois repositórios (a migration roda na subida no Render). Roteiro de
teste: com dono Pro, num estúdio com serviços (durações), criar 2
profissionais (um com serviços específicos), jornada de um deles,
ligar a agenda em Reservas e conferir a grade pública (interseção,
bloqueio removendo horário, ocupado removendo, "qualquer
profissional" caindo para o livre); agendar como visitante
(confirmado na hora com autoConfirm; desligando, nasce pendente para
confirmar), cancelar e ver o slot voltar, remarcar pelo dono e ver o
aviso no cliente; com dono Plus, conferir 403 ao criar profissional/
ligar agenda e a reserva genérica funcionando; no seed local, abrir
o Estúdio Beleza Serena Exemplo já com agenda no ar.

## Comanda digital: pedido pelo cardápio com validação no local (30/12/2026)

Pedido pelo cardápio para quem está no local, **v1 sem pagamento
online** (o acerto é no balcão, como comanda de papel). Só tipos com
comida: `beachKiosk`, `bar`, `pizzeria`, `cafe` e `iceCreamShop` —
estacionamento e estúdio de beleza ficam fora (área do dono: 400 em
português; público: 404, como o cardápio). É recurso **Pro/Multi** do
dono: `planFeatures.menuOrdering` novo no perfil (admin tudo true,
como sempre). **Grandfather**: ligar, configurar (modo, validade,
código, mesas) e **aceitar** pedido exige Pro (403 nomeando o Pro);
desligar/pausar, listar, excluir/desativar mesa, recusar/cancelar e
concluir pedido já aceito (pronto/entregue) é sempre permitido — dono
que caiu de plano não fica com comanda presa, mas pedido **novo** só
entra com dono Pro/Multi. O cardápio em si continua sem trava nenhuma.

**Desenho**

- **Configuração por local** (`MenuOrderSettings`, uma linha por
  local; sem linha = desligado): `enabled`, `validationMode`
  (`code` | `tableQr` | `both`, padrão `both`) e o **código curto** do
  local — 6 caracteres sem ambíguos (sem 0/O, 1/I/L), guardado só como
  **hash PBKDF2-SHA256** (50 mil iterações, sal = id do local; código
  curto com hash rápido cairia em força bruta offline se o banco
  vazasse). O código em claro aparece **uma única vez**, na resposta
  de gerar/trocar. Validade simples e configurável: `codeValidHours`
  omitido preserva o atual; 1–168 define a validade dos códigos
  gerados a partir daí; sem validade configurada, o código **vale até
  o dono trocar**. Mudar as horas não encurta o código que já está
  valendo. Trocar o código invalida o anterior e as sessões abertas
  com ele, na hora.
- **Mesas** (`MenuOrderTable`, teto **100/local**): nome/número do
  dono (1–40, ex.: "Mesa 1", "Balcão"), ativa/inativa e **token opaco
  de QR** (32 bytes aleatórios, guardado só como hash SHA-256). O
  token em claro só aparece ao criar a mesa e ao regenerar;
  **regenerar revoga o QR antigo na hora** (inclusive sessões abertas
  com ele), desativar/excluir idem. Link do QR:
  `/local/{id}?mesa={token}` (o front lê o parâmetro e valida).
- **Validação de presença** (cliente logado): código certo, QR de
  mesa ativa ou **reserva de mesa confirmada valendo agora** (começa
  em até 30 min e ainda não terminou — libera automaticamente, sem
  código; reserva para mais tarde não libera pedir de casa). Sucesso
  abre **sessão de 4 horas** (`MenuOrderValidation`: conta + local +
  mesa opcional + hash que validou). A cada pedido o servidor
  **reconfere tudo**: sessão não expirada, modo atual permite o
  método e código/token ainda é o atual — código trocado/expirado, QR
  girado, mesa desativada/excluída e modo mudado derrubam a sessão
  antes da hora. Tentativa errada tem freio: 10 falhas em 15 min por
  conta+local travam novas tentativas por 15 min (em memória;
  reiniciar a API zera — aceitável na v1). Dono não valida nem pede no
  próprio local (400).
- **Pedido** (`MenuOrder` + `MenuOrderItem`): itens do cardápio
  **disponíveis e com preço maior que zero** — item **"consultar"
  (preço 0) não entra**, com erro claro para pedir ao atendente
  (decisão da v1: comanda precisa de total fechado). Snapshot de
  nome/preço por linha (editar/excluir item depois não reescreve a
  comanda), observação por item (até 200) e do pedido (até 300),
  mesa congelada pelo nome quando a validação foi por QR. Tetos: 30
  linhas, 20 por item, 100 no total; mesmo item+observação repetidos
  fundem numa linha. Anti-spam por conta+local: **3 pedidos em aberto**
  e **10 por hora**. Sem validação válida, o pedido é recusado (400
  pedindo para validar). Pedido e decisões rodam em transação com
  lock da linha do local (mesmo padrão das reservas).
- **Status**: `received → accepted` (dono aceita/prepara) `→ ready →
  delivered`; `rejected` com motivo obrigatório de received/accepted;
  cliente cancela só em `received`; dono cancela de qualquer aberto
  (motivo opcional, vai em `rejectionReason`). Transição inválida é
  400 dizendo a situação atual. Dono lista **fila + histórico do dia**
  (sem `date`: abertos de qualquer dia + finalizados de hoje no fuso
  America/Sao_Paulo; com `date=YYYY-MM-DD`: só aquele dia; `status`
  filtra por cima; abertos primeiro, mais antigos na frente). Cliente
  lista os seus (recentes primeiro, teto 100).
- **Avisos** reusam a central (categoria `reservations` — é a
  preferência que dono/cliente já conhecem para pedidos no local, sem
  coluna nova) + SignalR + Web Push pelo `SaveAndPushAsync` de sempre,
  pós-commit: dono recebe `menuOrderNew` e
  `menuOrderCancelledByCustomer` (link `/meus-locais/{id}/pedidos`);
  cliente recebe `menuOrderAccepted/Ready/Delivered/Rejected/
  CancelledByOwner` (link `/meus-pedidos`, motivo quando houver).
  Evento SignalR novo **`menuOrderChanged`** `{ orderId, placeId,
  status }` para os dois lados (sincronização de tela, independe da
  preferência de avisos), no mesmo desenho do `reservationChanged`.
- **Métrica `menuOrder`** no painel do dono (totais/variação/série
  diária, campo `menuOrders`): registrada só pelo servidor, no pedido
  de verdade, na mesma transação; o endpoint público de eventos recusa
  o tipo. **Pontos: +10 ao cliente quando o dono marca entregue**,
  pelo livro-razão de sempre (`PointTransactions.MenuOrderId`
  denormalizado sem FK, índice único filtrado de dedupe por pedido —
  entregar não credita duas vezes), com aviso `pointsEarned` e
  `pointsChanged` pós-commit.

**Contrato**

- Dono (outro dono: 404; tipo sem comida: 400; sem plano: 403
  nomeando o Pro onde exige):
  `GET/PUT /parking-lots/{id}/menu-orders/settings`
  `{ enabled, validationMode, codeValidHours? }` →
  `{ enabled, validationMode, codeValidHours, hasCode,
  codeExpiresAtUtc }` (código nunca volta aqui);
  `POST .../menu-orders/settings/code/regenerate` →
  `{ code, codeExpiresAtUtc }` (única vez que o código aparece);
  `GET/POST /parking-lots/{id}/menu-order-tables`,
  `PUT/DELETE .../menu-order-tables/{tableId}` (DELETE: 204) e
  `POST .../menu-order-tables/{tableId}/regenerate-token` — criar e
  regenerar devolvem `{ table, token, orderUrlPath }`, listar devolve
  `{ items: [{ id, name, isActive, hasToken, createdAtUtc,
  updatedAtUtc }] }` sem token;
  `GET /parking-lots/{id}/menu-orders?status=&date=` → `{ items }`;
  `POST .../menu-orders/{orderId}/accept|ready|deliver|reject{reason}|
  cancel{reason?}` → pedido atualizado.
- Público/cliente: `GET /public/parking-lots/{id}/menu-ordering` (sem
  login, sem vazar código/token) → `{ enabled, validationMode,
  unavailableReason?, tablesEnabled }` — `enabled` só quando dá para
  pedir de verdade; `unavailableReason` é `disabled` (dono desligou)
  → `plan` (fora do plano do dono) → `noMenu` (sem item pedível), nessa
  ordem; `tablesEnabled` = modo permite QR e há mesa ativa.
  `POST /public/parking-lots/{id}/menu-ordering/validate`
  `{ code? | tableToken? }` (logado; vazio = tentar a reserva
  confirmada) → `{ validUntilUtc, tableName? }`.
  `POST /public/parking-lots/{id}/menu-orders`
  `{ items: [{ menuItemId, quantity, note? }], note? }` → 201 pedido.
  `GET /me/menu-orders` → `{ items }`;
  `POST /me/menu-orders/{id}/cancel`.
- Pedido: `{ id, placeId, placeName, tableName?, status,
  items: [{ menuItemId, name, unitPrice, quantity, note, lineTotal }],
  total, note, rejectionReason?, createdAtUtc, updatedAtUtc,
  customerName }` — `customerName` só na área do dono (no cliente vem
  null). Erros sempre `{ error }` em português, sem termo técnico.

**Migration**: **`AddMenuOrdering`** nos dois providers (SQL Server
`20261230193051`, PostgreSQL `20261230193109`; scripts idempotentes
`database/AddMenuOrdering.sql` e
`database/PostgresAddMenuOrdering.sql`) — cria `MenuOrderSettings`,
`MenuOrderTables`, `MenuOrderValidations`, `MenuOrders` e
`MenuOrderItems` (FKs em cascata do local/conta; `TableId`/
`MenuItemId` denormalizados sem FK, snapshot preserva o histórico sem
multiple cascade paths no SQL Server) e adiciona
`PointTransactions.MenuOrderId` + índice único filtrado de dedupe.
Sem variável nova; roda na subida no Render como as outras.

**Seed demo** (só Development, idempotente): o primeiro quiosque de
exemplo ganha a comanda ligada (modo `both`), **código de demonstração
`MARE42`** (conhecido de propósito para testar sem gerar outro —
nunca usar em local de verdade; o banco guarda o hash) e 4 mesas
("Mesa 1".."Mesa 4", token aleatório — para testar o QR, regenerar o
token na tela do dono demo e usar o link novo). Só onde ainda não
houver mesa nenhuma: rodar de novo não duplica nem religa o que o
dono desligou. Conta demo já é `multi`. Sem pedido fictício nem aviso.

**Fora de escopo nesta etapa**: pagamento online/sinal, item
"consultar" no pedido, chamar garçom, dividir conta, impressão de
comanda, preferência de avisos própria para pedidos (reusa a de
reservas) e freio de tentativas persistido/compartilhado entre
instâncias.

Preserve seu `appsettings.Development.json`, `wwwroot/uploads`,
`.gitignore` e `render.yaml` ao substituir a pasta; commit/push nos
dois repositórios (a migration roda na subida no Render). Roteiro de
teste: com dono Pro num bar/quiosque com cardápio, ligar a comanda em
Pedidos (modo both), gerar o código e criar 2 mesas (guardar o link
do QR de uma); como cliente (outra conta), abrir o local, validar com
o código, pedir 2 itens (um "consultar" tem que ser recusado) e ver o
pedido na fila do dono com seu nome; dono aceita → pronto → entregue,
conferindo os avisos no cliente e os +10 pontos em Meus pontos;
validar pelo QR da mesa, regenerar o token e confirmar que o QR
antigo parou; com dono Plus, conferir 403 ao ligar/aceitar e a lista
abrindo; no seed local, abrir o primeiro quiosque de exemplo e pedir
com o código `MARE42`.

## Comanda completa "Goomer": adicionais, estoque, Pix manual e divisão (30/12/2026)

Sobre a comanda v1 da seção anterior (validação de presença, código/QR/
reserva, fila do dono — tudo igual), esta etapa adiciona as quatro peças
que faltavam para o pedido fechar como nos cardápios digitais: **adicionais
por item, estoque finito, Pix manual e divisão da conta**. Delivery
continua fora. É o mesmo recurso **Pro/Multi** do dono
(`planFeatures.menuOrdering`, sem campo novo): ligar/configurar a comanda
(incluindo o Pix) e aceitar pedido exige Pro; desligar, limpar a chave,
listar, concluir/recusar/cancelar e fechar pagamento de pedido existente é
sempre permitido (grandfather). Outro dono é 404 em tudo, admin não
gerencia comanda de ninguém. O **editor de cardápio continua sem trava de
plano** (adicionais e estoque são cadastro do cardápio, como preço/foto
sempre foram); quem consome é a comanda Pro.

**Desenho por fase**

- **Adicionais por item** (`MenuItemOptionGroup` + `MenuItemOption`, por
  item de propósito, **sem reuso** entre itens): grupo com `name`,
  `required`, `minSelections`, `maxSelections`, `sortOrder` (teto 10
  grupos/item); opção com `name`, `priceDelta` ≥ 0 (soma ao preço base,
  nunca desconta), `isAvailable`, `sortOrder` (teto 50 opções/grupo).
  **Tamanho = grupo obrigatório** (min 1, max 1) com deltas: preço base é o
  do menor tamanho (P +0, M +8, G +15). Cardápio público e do dono expõem
  em cada item `optionGroups: [{ id, name, required, minSelections,
  maxSelections, sortOrder, options: [{ id, name, priceDelta,
  isAvailable, sortOrder }] }]` — no público só opções disponíveis; no
  dono, todas. Grupo obrigatório sem opção disponível torna o item não
  pedível (400 claro no pedido). No estúdio, adicionais são só cadastro —
  a agenda ignora.
- **Pedido com adicionais**: cada linha ganha `optionIds?`. O servidor
  confere: opção existe num grupo **daquele item**, está disponível, sem
  duplicar, e cada grupo respeita obrigatório/mínimo/máximo (400 em
  português nomeando item/grupo). `unitPrice = preço base + soma dos
  deltas`; snapshot em `MenuOrderItemOption` exposto como
  `items[].options: [{ optionId, groupName, optionName, priceDelta }]` —
  editar o cardápio depois não reescreve a comanda. Item sem grupo pede
  exatamente como antes.
- **Estoque finito** (`MenuItem.StockQuantity`, `null` = ilimitado, o
  padrão de sempre): o dono define/repõe no CRUD do item (`stockQuantity`
  no criar; no editar, omitido preserva, número define/repõe,
  `clearStockQuantity: true` volta para ilimitado). Item expõe
  `stockQuantity` e `isSoldOut` (dono desligou a disponibilidade **ou**
  estoque zerou) no público e no dono. A **baixa é transacional ao criar
  o pedido**, com lock das linhas dos itens em ordem de id (além do lock
  do local que já existia): insuficiente é 400 nomeando o item e o saldo,
  e sob concorrência nunca vende além nem fica negativo (testado: 10
  clientes disputando 3 unidades, exatamente 3 pedidos nascem).
  Cancelar (cliente antes do aceite ou dono) ou recusar **devolve uma
  única vez** (flag `StockSettled` no pedido + `StockDecremented` por
  linha — item que era ilimitado no pedido e virou finito depois não
  ganha estoque fantasma); entregue não devolve. Zerado = esgotado e não
  pedível, pelo mesmo caminho de antes.
- **Pix manual, sem PSP** (limites honestos abaixo): settings da comanda
  ganha `pixMode` (`off` padrão | `optional` | `required`),
  `pixReceiverName`, `pixReceiverCity`, `hasPixKey` e `pixKeyMasked` — a
  **chave inteira nunca volta em GET nem vai para log**. No PUT:
  `pixMode?/pixReceiverName?/pixReceiverCity?` omitidos preservam (string
  vazia limpa nome/cidade); `pixKey?` omitida preserva, vazia ou
  `clearPixKey: true` apaga. Ligar optional/required exige chave + nome +
  cidade; desligar não apaga a chave (religa sem redigitar); limpar a
  chave com o Pix ligado é 400 orientando desligar junto. Validação da
  chave é **leve, por formato** (documentada em `PixKey`): e-mail,
  telefone `+55`+DDD (aceita `(13) 99214-0115` e normaliza; 11 dígitos
  puros são lidos como CPF, não telefone), CPF e CNPJ numéricos com
  dígitos verificadores conferidos, ou aleatória (UUID). Chave de outra
  pessoa com formato válido o sistema não tem como saber — quem confirma
  é o banco do cliente ao pagar. O estado público
  (`GET /public/parking-lots/{id}/menu-ordering`) expõe `pixMode`.
- **Pagamento do pedido**: criar ganha `paymentChoice?`
  (`pix` | `payAtPlace`) — `off` só aceita no local (pedir Pix é 400),
  `required` exige Pix explícito (omitir é 400), `optional` o cliente
  escolhe (omitido = no local). A resposta do pedido ganha
  `paymentStatus` (`unpaid` | `awaitingConfirmation` | `paid` |
  `refundedManual`), `paymentMethod`, `pixPayload` (copia-e-cola, null se
  não é Pix), `pixTxId`, `splitPeople`, `splitParts` e `refundPending`.
  O payload é **EMV/BR Code de verdade**: GUI `br.gov.bcb.pix`, chave,
  valor exato com 2 casas, nome do recebedor normalizado (sem acento,
  maiúsculas, até 25), cidade até 15, txid alfanumérico de 25 (`M` + 24
  hex do id do pedido/parte, único e rastreável) e CRC16-CCITT
  (0xFFFF/0x1021) conferível. Chave/nome/cidade/valor/txid ficam em
  **snapshot no pedido**: trocar a chave do local depois não muda o
  copia-e-cola de pedido aberto. Fluxo: cliente paga no banco dele e
  avisa (`POST /me/menu-orders/{id}/payment/claim-paid`, unpaid →
  awaitingConfirmation); dono confere no banco dele e confirma
  (`POST /parking-lots/{id}/menu-orders/{orderId}/payment/confirm`,
  unpaid/awaiting → paid; vale também para pagar no local, recebido no
  balcão); estorno é manual (`POST .../payment/refund-manual`, paid/
  awaiting → refundedManual, só o dono). Recusar/cancelar com pagamento
  avisado/confirmado é **permitido** e acende **`refundPending: true`**
  até o dono estornar por fora e marcar — o status continua
  paid/awaitingConfirmation no histórico, sem fingir que o dinheiro
  voltou sozinho.
- **Divisão da conta**: `POST /me/menu-orders/{id}/split { people: 2..20 }`
  (cliente dono do pedido; pedido cancelado/recusado, já pago/estornado
  por inteiro não divide; não exige o pedido ser Pix). As partes somam o
  **total exato em centavos, resto distribuído nos primeiros** (R$ 10,00
  em 3 = 3,34/3,33/3,33). Cada parte tem Pix próprio quando configurado —
  snapshot do pedido se ele é Pix, senão a configuração atual do local;
  com Pix desligado e sem snapshot, a parte é só cálculo
  (`pixPayload: null`, acerto no local confirmado pelo dono). Recriar
  substitui as partes ainda não pagas; parte avisada/paga trava a
  recriação (400). `POST /me/menu-orders/{id}/split/{partId}/claim-paid`
  e `POST /parking-lots/{id}/menu-orders/{orderId}/split/{partId}/confirm`
  movem cada parte; com divisão, claim/confirm do pedido inteiro é 400
  orientando parte a parte (o estorno manual do inteiro continua valendo).
  `paymentStatus` do pedido é **derivado** das partes: todas paid = paid;
  alguma awaiting e nenhuma unpaid = awaitingConfirmation; senão unpaid
  (salvo `refundedManual`, que é final).
- **Avisos** reusam a central (categoria `reservations`) + SignalR
  (`menuOrderChanged` também nas mudanças de pagamento — o front refaz a
  leitura do pedido) + Web Push, pós-commit: dono recebe
  `menuOrderPaymentClaimed` e `menuOrderSplitPaymentClaimed` (por parte);
  cliente recebe `menuOrderPaymentConfirmed`,
  `menuOrderPaymentRefunded` e `menuOrderSplitPaymentConfirmed`.

**Limites honestos do Pix manual**: não há PSP, webhook nem confirmação
automática — "pago" é sempre o dono conferindo no banco dele e marcando;
cliente pode avisar sem ter pago (por isso awaitingConfirmation existe e
quem decide é o dono); estorno é o dono devolvendo por fora e marcando
(`refundPending` só sinaliza a pendência, não move dinheiro); a chave é
do dono, então o dinheiro cai direto na conta dele, sem taxa nem
intermediário — e sem garantia nenhuma da plataforma sobre o pagamento.

**Contrato (rotas novas)**

- Editor de adicionais (dono; outro dono 404; estacionamento 400):
  `POST /parking-lots/{id}/menu/items/{itemId}/option-groups` (201),
  `PUT|DELETE .../option-groups/{groupId}` (DELETE 204),
  `PUT .../items/{itemId}/option-groups/order { groupIds }` → item;
  `POST .../option-groups/{groupId}/options` (201),
  `PUT|DELETE .../options/{optionId}` (DELETE 204),
  `PUT .../option-groups/{groupId}/options/order { optionIds }` → grupo.
  PUTs de grupo/opção: omitido preserva, `sortOrder` reposiciona.
  Estoque no CRUD do item existente (ver acima).
- Settings: `GET|PUT /parking-lots/{id}/menu-orders/settings` com os
  campos Pix acima. Público: `pixMode` no estado da comanda.
- Pedido: `POST /public/parking-lots/{id}/menu-orders` com
  `items[].optionIds?` e `paymentChoice?`; resposta com os campos de
  pagamento/divisão acima (vale para criar, listar do dono/cliente e
  todas as decisões).
- Pagamento/divisão: rotas `claim-paid`/`confirm`/`refund-manual`/`split`
  listadas no desenho. Erros sempre `{ error }` em português.

**Migration**: **`AddMenuOrderingGoomer`** nos dois providers (SQL Server
`20261230202559`, PostgreSQL `20261230202616`; scripts idempotentes
`database/AddMenuOrderingGoomer.sql` e
`database/PostgresAddMenuOrderingGoomer.sql`) — cria
`MenuItemOptionGroups`, `MenuItemOptions`, `MenuOrderItemOptions` e
`MenuOrderSplitParts` (índice único pedido+parte) e adiciona
`MenuItems.StockQuantity`, os campos Pix em `MenuOrderSettings`, os campos
de pagamento/snapshot/divisão em `MenuOrders` (pedidos antigos nascem
`payAtPlace`/`unpaid`) e `MenuOrderItems.StockDecremented`. Sem variável
nova; roda na subida no Render como as outras.

**Seed demo** (só Development, idempotente por guarda): o primeiro
quiosque de exemplo ganha, além da comanda da v1, **Pix fictício
`optional` com chave `exemplo@mare.local`** (domínio `.local`, não recebe
de verdade — só para ver o copia-e-cola nascer; nunca usar em local real),
um item com grupo obrigatório **Tamanho** (P +0, M +8, G +15) +
**Adicionais** (até 3) e outro item com **estoque finito de 12**. Rodar o
seed de novo não duplica nem sobrescreve edição do dono demo.

**Verificação feita nesta etapa** (PostgreSQL real descartável, HTTP de
verdade, 92 + 12 conferências): adicionais (obrigatório faltando, máximo
estourado, opção de outro item/esgotada/duplicada, preço e snapshot,
snapshot imune a edição do cardápio, sem grupo intacto, CRUD e
reordenação), estoque (insuficiente nomeando, baixa, zerou esgotado,
devolução no cancelar/recusar, entregue não devolve, reposição e voltar
para ilimitado, **concorrência 10×3 vendendo exatamente 3**), Pix (payload
parseado por parser independente no teste + CRC válido, valor/txid,
required sem Pix 400, off/optional, claim/confirm/refund, chave mascarada
e formatos e-mail/telefone/CPF/CNPJ/aleatória, snapshot após trocar a
chave, `refundPending`), divisão (soma exata com resto, Pix por parte,
claim/confirm por parte, status derivado, recriar, sem Pix só cálculo),
gating Pro (Plus 403 ao ligar comanda+Pix), outro dono e admin 404 e
preflight CORS com a origem do front. **Não testado**: SQL Server real
(só migration gerada e `has-pending-model-changes` limpo nos dois
providers — o lock de itens lá usa `UPDLOCK, ROWLOCK`, mesmo desenho do
lock do local já existente), pagamento Pix de verdade num banco (a chave
de exemplo é fictícia de propósito) e o front.

Preserve seu `appsettings.Development.json`, `wwwroot/uploads`,
`.gitignore` e `render.yaml` ao substituir a pasta; commit/push nos dois
repositórios (a migration roda na subida no Render). Roteiro de teste: no
seed local, abrir o primeiro quiosque de exemplo, validar com `MARE42`,
pedir o item com Tamanho/Adicionais escolhendo M + bacon pagando com Pix,
conferir o copia-e-cola (colar num app de banco só para ver nome/valor —
a chave é fictícia, não pague), avisar que pagou e, como dono demo,
confirmar em Pedidos; dividir outro pedido em 3 e confirmar parte a
parte; zerar o estoque do item finito pedindo as 12 unidades em dois
pedidos e ver o esgotado, cancelar e ver o estoque voltar; com dono Plus,
conferir 403 ao ligar a comanda/Pix.

## Vários serviços num agendamento + tipo padaria (30/12/2026)

**Vários serviços na agenda de estúdio** (pedido do Claudio: corte +
barba no mesmo atendimento). O cliente escolhe **1 a 10 serviços**;
duração total = soma das durações, preço total = soma dos preços, e a
grade só oferece profissional que **atende todos** os serviços
escolhidos ("qualquer profissional" segue a mesma regra). Modelo:
tabela filha **`ReservationServices`** — um item por serviço com
snapshot (nome, duração, preço, ordem; FK do item para o serviço do
cardápio é `SET NULL`/desvínculo, snapshot fica) — e as colunas
legadas de `Reservations` viram o resumo compatível (`serviceId` =
primeiro, `serviceName` = nomes unidos com " + ", duração/preço =
totais), então telas e avisos antigos continuam lendo certo.
Contrato: `CreateReservationRequest` ganha **`serviceIds`** (o
`serviceId` único antigo continua valendo; os dois juntos: a lista
manda e o `serviceId` precisa estar nela, senão 400);
`ReservationResponse` ganha **`services`** (lista de snapshots na
ordem; vazia na reserva genérica; agendamento antigo sem itens
sintetiza 1 item do snapshot legado); a grade aceita
`?serviceIds=id1,id2` (e o `?serviceId=` antigo) e responde
`serviceIds` + `totalPrice` com `durationMinutes` = total. Validações
400 em português: lista vazia, repetido, mais de 10, serviço fora do
catálogo/esgotado, profissional que não atende todos. Lock da linha
do local e reconferência na transação intactos (concorrência pelo
mesmo horário com vários serviços: só um entra). Remarcar mantém os
serviços e exige profissional que atenda todos. Avisos citam os
serviços e o total ("Total: R$ X", omitido se zero/consultar).
**Migration `AddStudioBookingMultipleServices`** nos dois providers
(SQL Server `20261231002424`, PostgreSQL `20261231002448`; scripts
idempotentes `database/AddStudioBookingMultipleServices.sql` e
`database/PostgresAddStudioBookingMultipleServices.sql`): cria
`ReservationServices`, alarga `Reservations.ServiceName` para 1000 e
faz **backfill** — agendamento antigo ganha 1 item a partir do
snapshot legado. Roda na subida no Render, sem variável nova.

**Tipo padaria** (`"bakery"`), oitavo tipo, comportamento de comida
igual café/bar: cardápio, comanda digital, cupons, agenda de
eventos, reserva de mesa, movimento, faixa de preço e destino da
Noite completa. Entra no grupo da busca
`type=bar,pizzeria,cafe,iceCreamShop,bakery`. Comodidades próprias:
`breakfast` (café da manhã) e `customOrders` (encomendas) — bits
novos 24/25 na flag — mais `delivery`, `wifi`, `outdoorArea`,
`petFriendly`, `kidsArea`, `accessible`, `pix`, `creditCard`.
Solicitação de dono novo aceita padaria. **Sem migration**: tipo é
texto e comodidade é flag inteira (`has-pending-model-changes`
limpo nos dois providers). Seed ganha **2 padarias fictícias**
(34 locais no total) com cardápio, cupom, eventos, avaliações e
reserva de mesa ligada.

**Verificação desta etapa** (PostgreSQL real descartável, HTTP de
verdade, 40/40): vários serviços (grade com soma de duração/preço e
só profissional que atende todos, profissional parcial pedido = 400,
agendar 2 serviços com snapshots e totais, dono vê a lista,
concorrência 6 pedidos no mesmo horário = 1 entra, compatibilidade
`serviceId` único, `serviceId` fora da lista = 400, remarcar mantém
serviços/duração, gating dono Plus = grade 400 e agendar 403) e
padaria (busca `type=bakery` traz as 2 do seed, grupo Comer e beber
inclui, detalhe com comodidades próprias e cardápio, comanda
elegível, Noite completa com destino padaria, dono cria padaria,
comodidade incompatível = 400, solicitação de dono como padaria,
reserva de mesa), seed idempotente (2ª vez: 0 criados, 34 já
existiam) e preflight CORS. **Não testado**: SQL Server real (só
migration gerada + `has-pending-model-changes` limpo nos dois
providers), produção/Render/Neon e o front.

Preserve seu `appsettings.Development.json`, `wwwroot/uploads`,
`.gitignore` e `render.yaml` ao substituir a pasta; commit/push nos
dois repositórios (a migration roda na subida no Render). Roteiro de
teste: numa barbearia/estúdio com agenda ligada, escolher 2 serviços
(ex.: corte + barba) e conferir duração/preço somados, grade só com
quem atende os dois e resumo antes de confirmar; na busca, aba
Comer e beber → chip Padarias (as 2 de exemplo só existem no seed
local; padarias reais entram depois da publicação).

## Transferência de local entre contas (31/12/2026)

- Dono atual transfere o próprio local pelo e-mail de outra conta
  dona existente: `POST /parking-lots/{id}/transfer` com
  `{ email, confirmEmail }` iguais (confirmação contra erro de
  digitação). Administração transfere qualquer local:
  `POST /admin-api/places/{id}/transfer`, mesmas regras.
- Destino precisa existir, não estar bloqueado e ter acesso de
  dono aprovado (administração pode receber sempre); senão 400 em
  português. Local de outro dono na rota do dono é 404; não-admin
  na rota admin é 403.
- Só muda o dono: status de aprovação, dados, galeria, cardápio,
  reservas e pedidos acompanham o local. Auditoria no log do
  servidor e aviso `placeTransferred` ao novo dono (central +
  SignalR + push). Sem migration e sem variável nova.


## Tipo perfumaria (31/12/2026)

**Tipo perfumaria** (`"perfumery"`, `PlaceType.Perfumery = 8`), nono tipo,
comportamento de não-estacionamento (faixa de preço, movimento, tags,
descrição). Catálogo de produtos reusando o cardápio
(`MenuCategory`/`MenuItem`, foto/preço — 0 = "consultar" — e estoque
`stockQuantity`: 0 = esgotado automático no público; o dono gere a
quantidade pelo CRUD de itens existente, plano Essencial como o
cardápio). **Sem comanda** (`MenuOrderService.IsFoodType` não inclui:
settings do dono 400, estado público 404) e **sem reserva** (ligar nas
settings e pedir reserva são 400 em português; desligar legado é
tolerado). Cupom/pontos/eventos/métricas/favoritos/avaliações/Noite
completa genéricos como os demais não-estacionamentos. Comodidades:
`samples` (amostras/tester, bit 26) e `giftWrap` (embalagem para
presente, bit 27) novas + `customOrders`, `accessible`, `wifi`, `pix`,
`creditCard` — sem `delivery`. **Sem migration**: tipo é texto na
coluna (`has-pending-model-changes` limpo nos dois providers). Seed
ganha **2 perfumarias fictícias** com catálogo (estoque variado, um
esgotado e um "consultar" em cada), horários, avaliações próprias,
cupom e eventos; sem reserva ligada nelas. Testado localmente: build
Release 0 erros e HTTP com Postgres real descartável (criar
perfumaria, comodidade inválida 400, busca `type=perfumery` e em lista,
catálogo com estoque 0 esgotado público e reposição pelo dono, comanda
recusada, reserva recusada nas settings e no pedido, cadastro de dono
pedindo `perfumery`, seed idempotente). **Não testado**: SQL Server
real, produção/Render/Neon e o front.

## Trânsito TomTom: tiles + tempo de carro (31/12/2026)

Camada de trânsito no mapa, tempo de carro até o local, rota com
passo a passo em pt-BR, raio de alcance de carro (isócrona) e mapa
de calor de movimento dos locais, via
[TomTom](https://docs.tomtom.com) (Traffic API + Routing API; o mapa
de calor é dado da própria Maré), com a
**chave só no servidor**: o navegador nunca vê a chave — pede tudo à
própria API, que faz proxy. Sem chave configurada a API sobe normal e
a camada fica desligada graciosa (o front esconde), igual ao push sem
VAPID. Sem migration e sem tabela nova.

### Endpoints (públicos, sem login)

- **`GET /public/traffic/config`** → `{ "enabled": true|false }`. Só
  isso: a chave nunca sai do servidor. `enabled: false` = front
  esconde camada de trânsito e tempo de carro, sem tratar como erro.
  `Cache-Control: public, max-age=60`.
- **`GET /public/traffic/tiles/{layer}/{z}/{x}/{y}.png`** → tile PNG
  256×256 transparente para sobrepor no mapa. `layer=flow` é o fluxo
  (velocidade atual relativa ao fluxo livre, estilo `relative0` da
  TomTom: verde livre → vermelho parado, cinza = via fechada);
  `layer=incidents` são incidentes/atrasos (estilo `s3`, com ícones).
  Validação: camada só essas duas, zoom 0–22, `x`/`y` dentro da grade
  do zoom (0..2^z−1) — fora disso, 400 em português. Proxy com cache
  em memória de ~2 min (teto de 2.000 tiles) e
  `Cache-Control: public, max-age=120`. Sem chave = 503; TomTom fora
  do ar, timeout ou cota estourada = 502 com mensagem genérica (nunca
  vaza chave, URL nem corpo da TomTom).
- **`GET /public/traffic/drive-time?fromLat=&fromLng=&toLat=&toLng=`**
  → `{ "minutes": 23.5, "delayMinutes": 4.0, "distanceKm": 8.42 }`:
  tempo da rota de carro mais rápida **já com o trânsito atual**
  (`traffic=true`), quanto dele é atraso de trânsito (`delayMinutes`
  pode vir `null` se a fonte não trouxer) e a distância da rota.
  Origem/destino são arredondados a 3 casas (~110 m) antes de sair do
  servidor — a TomTom nunca recebe a coordenada exata da pessoa — e a
  resposta é cacheada ~5 min por essa grade (teto de 1.000 entradas),
  com `Cache-Control: public, max-age=300`. Coordenada faltando/fora
  do globo ou distância em linha reta acima de 600 km = 400; origem
  colada no destino (<50 m) responde zeros sem gastar chamada; sem
  chave ou fonte fora = 503 gracioso.

- **`GET /public/traffic/route?fromLat=&fromLng=&toLat=&toLng=`** →
  resumo igual ao tempo de carro mais `points` (linha da rota como
  pares `[latitude, longitude]`, no máximo ~1.500 pontos amostrados)
  e `steps`, o **passo a passo das manobras em pt-BR**
  (`instructionsType=text&language=pt-BR` na mesma chamada da
  geometria, sem custo extra de cota). Cada passo traz
  `instruction` (texto pronto, ex.: "Vire à direita na Rua Oswaldo
  Cruz"; sem texto da fonte, o servidor monta um curto em pt-BR do
  código da manobra), `maneuver` (código da TomTom: `DEPART`,
  `TURN_RIGHT`, `ROUNDABOUT_RIGHT`, `ARRIVE` etc. — o front mapeia
  para seta/ícone e trata código desconhecido como seguir em
  frente), `instructionType`, `street`, `roadNumbers`,
  `signpostText`, `exitNumber`, `roundaboutExitNumber`,
  `distanceFromStartMeters`, `distanceFromPreviousMeters` ("em
  300 m, vire..."), `distanceToNextMeters` (`null` na chegada),
  `travelTimeFromStartSeconds` e `latitude`/`longitude` do ponto da
  manobra (campos sem dado vêm `null`/lista vazia). Teto de 500
  passos. `steps: null` = a fonte não trouxe instruções (a linha
  continua válida, o front esconde a lista) — campo novo e opcional,
  front antigo que só lê resumo/`points` não quebra. Mesmas regras
  do tempo de carro (grade de 3 casas, cache ~5 min, 600 km, 503
  gracioso); origem colada no destino responde passo único de
  chegada sem gastar cota. Atribuição na UI: "Rota: TomTom".
- **`GET /public/traffic/reachable-range?lat=&lng=&minutes=5,10,15&mode=car`**
  → **raio de alcance de carro** (isócrona com o trânsito atual,
  `calculateReachableRange` com orçamento de tempo):
  `{ "mode": "car", "center": [lat, lng], "ranges": [{ "minutes": 5,
  "boundary": [[lat, lng], ...] }, ...] }`, contorno fechado (último
  ponto repete o primeiro) e amostrado para no máximo ~1.000 pontos
  por faixa. `minutes` é opcional (omitido = `5,10,15`; só esses
  valores, outro = 400) e `mode` é opcional (omitido ou `car`).
  **A pé não existe neste endpoint**: a TomTom proíbe
  `travelMode=pedestrian`/`bicycle` no `calculateReachableRange`,
  então `mode=pedestrian` é 400 explicando o limite — a pé o front
  desenha círculo estimado rotulado como estimativa, sem fingir
  alcance por vias. Origem arredondada a 3 casas, cache ~5 min por
  grade+faixa, faixas buscadas em paralelo e resposta pode vir
  **parcial** (só as faixas que a fonte entregou; todas falhando ou
  sem chave = 503). O polígono é aproximação da fonte (pode incluir
  trecho inalcançável e omitir alcançável): a UI apresenta como
  "alcance aproximado". Atribuição na UI: "Alcance: TomTom". Cada
  faixa sem cache é 1 chamada de Routing na cota (pedir as três de
  uma vez = até 3).
- **`GET /public/parking-lots/heatmap?maxAgeHours=&minLat=&maxLat=&minLng=&maxLng=`**
  → **mapa de calor de movimento** (não usa TomTom nem chave):
  `{ "generatedAt": "...", "maxAgeHours": 24, "totalPoints": N,
  "points": [{ "id", "type", "latitude", "longitude",
  "intensity": 0–1, "source": "liveStatus"|"parkingOccupancy",
  "liveStatus", "updatedAt" }] }`. Só local ativo e aprovado, só
  coordenada pública e intensidade — nenhum dado pessoal/do dono.
  Intensidade: movimento informado pelo dono (`quiet` 0,35,
  `moderate` 0,65, `busy` 1,0) ou, no estacionamento, ocupação das
  vagas (`1 − livres/total`, só com total conhecido maior que zero;
  vazio/ocupação 0 e total desconhecido ficam fora; `liveStatus`
  vem `null` no estacionamento, sem rótulo inventado). **Frescor**:
  só entra sinal informado nas últimas `maxAgeHours` horas (padrão
  24, aceito de 1 a 168, fora = 400) — movimento velho não pinta o
  mapa como se fosse agora; sinal sem carimbo fica fora. Recorte
  opcional do mapa com os quatro limites juntos (parcial/invertido
  = 400). Teto de 2.000 pontos (maior intensidade primeiro;
  `totalPoints` maior que `points.length` = truncado). Cache ~1 min
  no servidor (por janela+recorte) e `Cache-Control: public,
  max-age=60`. Lista vazia é resposta normal (sem movimento recente
  informado), não erro.

Freio anti-abuso por IP (só memória, IP nunca gravado): 600
tiles/min, 60 tempos/min, 30 rotas/min, 20 raios de alcance/min e
60 mapas de calor/min por IP — folga para uso real (uma tela de
mapa pede dezenas de tiles), corte para varredura queimando cota.
Timeouts curtos (tile 5 s, rota 8 s, isócrona 9 s): trânsito atrasado é pior que
camada escondida. Falha da fonte não é cacheada; a próxima chamada
tenta de novo. Log do servidor nunca traz chave, URL da TomTom,
coordenada nem corpo da resposta (o log padrão do HttpClient é
desligado justamente porque ele logaria a URL com a chave) — na
subida, um log único diz se o trânsito está ligado ou desligado, sem
o valor da chave.

**Atribuição (obrigatória pelos termos da TomTom):** quando a camada
estiver visível, o front exibe "Trânsito: TomTom" / "© TomTom" junto
ao mapa, sem esconder nem diminuir a atribuição do mapa base.

### Ligar: criar a conta gratuita e colar a chave no Render

A chave é segredo: ela vai **direto do painel da TomTom para o painel
do Render**, sem passar pelo chat, pelo Git nem pelo front.

1. Acesse [developer.tomtom.com](https://developer.tomtom.com) e
   crie uma conta gratuita de desenvolvedor (plano gratuito, **sem
   cartão de crédito**). Confirme o e-mail se ele pedir.
2. No painel (Dashboard), crie uma **app** (ou use a app padrão que a
   conta já traz) e copie a **API key** dela. A mesma chave serve
   para Traffic (tiles) e Routing (tempo de carro) — não precisa
   criar uma chave por produto. Se o painel oferecer restringir a
   chave por produto/domínio, a restrição por domínio **não** se
   aplica aqui (quem chama é o servidor, não o navegador); deixe sem
   restrição de domínio ou restrinja só aos produtos Traffic +
   Routing, se a opção existir.
3. No [Render](https://dashboard.render.com), abra o serviço
   **mare-api** → **Environment** → **Add Environment Variable**:
   nome `TomTom__ApiKey`, valor = a chave copiada da TomTom. Salve —
   o Render faz redeploy sozinho. (O `render.yaml` já declara a
   variável como `sync: false`, então ela nunca entra no Git; quem
   recriar o Blueprint é perguntado por ela e pode deixar vazio.)
4. Confira: `GET /public/traffic/config` na API deve responder
   `{ "enabled": true }` e o log de subida deve dizer "Trânsito
   TomTom ligado". Se responder `enabled: false`, a variável não
   chegou (nome exato: `TomTom__ApiKey`, com dois underscores).

Localmente, o mesmo nome de variável de ambiente serve
(`TomTom__ApiKey=...` antes de subir a API) ou user-secrets do
dotnet — nunca cole a chave num arquivo versionado. A seção `TomTom`
do `appsettings.json` traz só a chave vazia (desligado) e a base
pública `https://api.tomtom.com` (`TomTom:BaseUrl`, configurável só
para stub de teste/troca de endpoint; valor inválido derruba só o
trânsito, nunca a API).

### Cotas do plano gratuito

Referência de dezembro/2026 da página de preços da TomTom
([docs.tomtom.com/pricing](https://docs.tomtom.com/pricing) — confira
os valores atuais lá e no painel da sua conta, eles mudam): plano
gratuito sem cartão, com cota **mensal por API** — cerca de **200 mil
tiles raster/mês** (Traffic) e **20 mil requisições de Routing/mês**.
Os caches do servidor (tile 2 min, tempo 5 min por grade) fazem o
consumo real ficar bem abaixo do número de visitas: tile repetido na
mesma vista/cidade não chama a TomTom de novo. Ao estourar a cota
gratuita, as chamadas passam a falhar (tile = 502, tempo = 503, front
esconde a camada) — não vira cobrança sem você contratar um plano
pago/crédito na TomTom; confira as condições atuais no painel antes
de ligar qualquer plano pago. Acompanhe o consumo no Dashboard da
TomTom (usage por app/chave).

Nota de futuro: a TomTom recomenda as APIs novas "Orbis" para
integrações novas e mantém as clássicas (as usadas aqui:
`traffic/map/4/tile/...` e `routing/1/calculateRoute`) suportadas.
Se um dia migrar, muda só o provider no servidor — o contrato
público `/public/traffic/*` fica igual.

Testado localmente: build Release 0 erros/avisos; API subida sem
chave (config `enabled: false`, tile/tempo 503, validações 400) e
com chave falsa (config `enabled: true`, fonte inalcançável = 502/
503 gracioso, chave ausente de respostas e log); provider exercitado
em processo com handler falso (URLs/estilos da TomTom, parse do
resumo da rota, cache de tile e de grade, upstream 500 = 502).
Passo a passo/isócrona/mapa de calor (01/01/2027): harness em
processo com handler falso da TomTom (parse das instruções pt-BR,
distâncias entre manobras, fallback sem `message`, contorno fechado
da isócrona, faixa falhando = resposta parcial, `mode=pedestrian`/
`minutes` inválido = 400) e repositório do calor em SQLite
descartável (projeção só de aprovado com sinal, intensidades,
frescor de 24 h, recorte e validações), mais HTTP local da API
(config, 400s novos e 503 gracioso com a fonte inalcançável do
sandbox de teste). **Não testado com chave real** da TomTom nem em
produção/Render — conferir após colar a chave (passo 4 acima) e
após cada deploy (rota com `steps`, isócrona e calor em produção).

## Login com Google (02/01/2027)

Entrar/criar conta com Google (Google Identity Services), ao lado do
login por e-mail/senha (que continua igual). O front busca
`GET /auth/google/config`; sem Client ID configurado, `enabled:false`
e o botão nem aparece. Com ele, o botão oficial do Google devolve um
ID token, o front manda para `POST /auth/google` e a API valida com a
biblioteca oficial do Google (assinatura, emissor, validade, audiência
e e-mail verificado) antes de emitir o JWT da Maré. Conta já vinculada
entra direto; e-mail verificado igual ao de conta existente vincula
nela sem duplicar; conta nova nasce visitante (ou dono `pending` com
`accountType:"owner"` + `ownerRequest`, igual ao cadastro por senha),
com foto do Google se houver e senha aleatória inutilizável (senha só
via "esqueci minha senha"). Migration `AddGoogleSubject` nos dois
providers (coluna `Users.GoogleSubject`, índice único filtrado).

### Ativar (uma vez, no Google Cloud + Render)

1. [Google Cloud Console](https://console.cloud.google.com/) → crie ou
   escolha um projeto (ex.: `Mare`).
2. **APIs e serviços → Tela de consentimento OAuth**: tipo **Externo**,
   nome do app `Maré`, e-mail de suporte e do desenvolvedor; salve e
   **publique** o app (senão só e-mails de teste entram).
3. **APIs e serviços → Credenciais → Criar credenciais → ID do cliente
   OAuth → Aplicativo da Web**, nome `Mare Web`.
4. Em **Origens JavaScript autorizadas**, adicione exatamente:
   `https://marecidade.com.br`, `https://www.marecidade.com.br` e,
   para teste local, `http://localhost:4200`. URI de redirecionamento
   não é necessária (o fluxo é o botão GIS com ID token).
5. Copie o **ID do cliente** (termina em `.apps.googleusercontent.com`;
   é público, não é segredo — não existe client secret neste fluxo) e
   cole no Render em **Environment → `GoogleAuth__ClientId`**, salvando
   (o Render redeploya sozinho). Não cole no chat nem no Git.
6. Abra `marecidade.com.br/login`: o botão "Continuar com Google"
   aparece sozinho, sem rebuild do front.
