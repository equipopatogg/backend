# API PactoGG — guía para el equipo Móvil

**Actualizado:** 2026-11-12 (v0.12.0; los cambios de cada versión están al final) · **Contrato vinculante:** [`api/openapi.yaml`](../api/openapi.yaml) (ábrelo en <https://editor.swagger.io> → File → Import file).

## 1. Direcciones

| Uso | URL |
|---|---|
| **Base de la API** | `https://52-3-200-211.sslip.io` |
| Salud | `https://52-3-200-211.sslip.io/health` → `Healthy` |
| CDN de imágenes | `https://d3shxplwv8bmvp.cloudfront.net` |

- Ponla en configuración (`BuildConfig.API_BASE_URL` o `local.properties`), **nunca escrita en el código**: si la infraestructura se destruye y se vuelve a crear, la IP y la URL cambian.
- Solo HTTPS (certificado válido de Let's Encrypt); `network_security_config` puede bloquear texto plano.
- Todas las rutas van bajo `/api/v1`. No hay Swagger en producción: usen el `openapi.yaml`.

## 2. Formato

- Peticiones y respuestas JSON en UTF-8, campos en `snake_case`. Campos desconocidos → `400 INVALID_INPUT`.
- Éxito: `{ "data": ..., "meta": { ... } }` (`meta` solo en listas: `has_more`, `next_cursor`).
- Error: `{ "code": "INVALID_CREDENTIALS", "message": "...", "request_id": "...", "details": {...} }`. La app decide por `code`, no por `message`.
- Fechas ISO-8601 UTC (`2026-11-10T23:59:00Z`). IDs: 24 caracteres hex.
- Listas con cursor: `?limit=20&cursor=<next_cursor>` (máximo 50).

## 3. Sesión (siempre viva)

1. `POST /auth/register` o `POST /auth/login` → `access_token` (15 min), `refresh_token`, `expires_in`.
2. Guarden ambos cifrados (EncryptedSharedPreferences / DataStore cifrado).
3. Cada petición protegida: `Authorization: Bearer <access_token>`.
4. Antes de que venza (o al recibir `401`), `POST /auth/refresh` con `{ "refresh_token": "..." }`. **El refresh rota**: guarden el nuevo y descarten el anterior; reutilizar uno viejo da `401`. Un `Authenticator` de OkHttp con mutex lo resuelve.
5. Si `/auth/refresh` da `401` → ir a iniciar sesión.
6. Logout: `POST /auth/logout` con `{ "refresh_token": "..." }` (o `{ "all": true }` para todos los dispositivos) → `204`; luego borrar datos locales.

## 4. Endpoints disponibles hoy

| ID | Método y ruta | Auth | Cuerpo mínimo | Respuesta |
|---|---|---|---|---|
| USR-01 | `POST /api/v1/auth/register` | No | `email`, `password` (12–128), `nickname` (`^[A-Za-z0-9_.-]{3,24}$`), `accept_privacy: true`, `privacy_version: "2026-10-01"`, `device_id?` | `201` sesión; `422 PASSWORD_COMPROMISED` si la contraseña es común, filtrada o contiene el correo o el apodo |
| AUTH-01 | `POST /api/v1/auth/login` | No | `email`, `password`, `device_id?` | `200` sesión; `401 INVALID_CREDENTIALS`; `429` tras 5 fallos |
| AUTH-02 | `POST /api/v1/auth/google` | No | `id_token` (de Google Sign-In / Credential Manager con el **Client ID web** del backend); la primera vez además `nickname`, `accept_privacy: true`, `privacy_version` | `200` sesión (ya existía) o `201` (creada); `422 NICKNAME_REQUIRED` → muestra la pantalla de apodo y reintenta; `401 INVALID_GOOGLE_TOKEN`; `503` si el backend no tiene Client ID |
| AUTH-03 | `POST /api/v1/auth/refresh` | No | `refresh_token`, `device_id?` | `200` sesión nueva |
| AUTH-04 | `POST /api/v1/auth/logout` | Sí | `refresh_token?`, `all?` | `204` |
| GRP-01 | `POST /api/v1/groups` | Sí | `name` (2–40), `settings?` (`jurors`, `consensus`, `bond_options`) | `201` grupo con `invite_code`, `my_role`, `my_points` |
| CON-01 | `POST /api/v1/groups/{gid}/contracts` (o `POST /api/v1/contracts` con `group_id`) | Sí | `game`, `condition`, `reward` (3–80, sin dinero), `deadline` (futuro), `bond_required` (de `bond_options`), `target_type` `group`\|`member`, `target_id` si es `member` | `201` contrato `open` |
| EVI-02 | `POST /api/v1/contracts/{id}/evidence` | Sí | JSON `{ "type": "link", "url": "https://youtube.com/..." }` **o** `multipart/form-data` con `file` (JPEG/PNG/WebP ≤ 5 MB) | `201`; la imagen se modera antes de guardarse (`422 CONTENT_REJECTED`) |
| TOR-02 | `GET /api/v1/groups/{gid}/tournaments` (o `GET /api/v1/tournaments?group_id=`) | Sí | filtros `status`, `game`, `limit`, `cursor` | `200` lista con bracket |
| USR-02 | `GET /api/v1/users/me` | Sí | — | `200` perfil: `nickname`, `avatar_id`, `stats` (`completed`, `cheated`, `streak`, `trophies`, `word_index`), `groups_count` |
| USR-03 | `PATCH /api/v1/users/me` | Sí | `nickname?`, `avatar_id?` (al menos uno; un color quita la foto) | `200` perfil; `409 NICKNAME_ALREADY_EXISTS`; `422 CONTENT_REJECTED` si la moderación lo rechaza |
| USR-07 | `POST /api/v1/users/me/avatar` | Sí | multipart `file` (JPEG, PNG o WebP, ≤ 5 MB) | `200` perfil con `avatar_id=photo` y `avatar_url`; `422 CONTENT_REJECTED`, `UNSUPPORTED_MEDIA_TYPE` o `IMAGE_TOO_LARGE`; `503` si Rekognition o S3 no responden |
| USR-06 | `GET /api/v1/users/check-nickname?nickname=` | **No** | — | `200 { nickname, available }`; `422` formato; `429` tras 20/min |
| GRP-02 | `GET /api/v1/groups` | Sí | `q?`, `limit`, `cursor` | `200` lista de mis grupos con `my_role` y `my_points` |
| GRP-03 | `GET /api/v1/groups/{id}` | Sí | — | `200` grupo; `403 NOT_GROUP_MEMBER`; `404` |
| MEM-01 | `POST /api/v1/groups/join` | Sí | `code` (6 caracteres, da igual mayúsculas) | `200` grupo (`my_role: member`, `my_points: 100`); `404` código; `409 ALREADY_MEMBER` / `GROUP_FULL` (20) / `GROUP_LIMIT_REACHED` (5); `429` tras 10 intentos en 10 min |
| MEM-02 | `GET /api/v1/groups/{id}/members` | Sí | `q?` (prefijo del apodo), `limit`, `cursor` | `200` lista: `user_id`, `nickname`, `avatar_id`, `avatar_url?`, `role`, `points_balance`, `joined_at` |
| CON-02 | `GET /api/v1/groups/{gid}/contracts` | Sí | `status?`, `mine?=true`, `game?`, `q?`, `limit`, `cursor` | `200` tablero (más reciente primero) |
| CON-03 | `GET /api/v1/contracts/{id}` | Sí | — | `200` reto con `accepted_by`, `evidence_count`, `version`… |
| CON-06 | `POST /api/v1/contracts/{id}/accept` | Sí | sin cuerpo, o `{ "version": n }` | `200` reto `in_progress` + `my_points` (saldo tras la fianza); `402 INSUFFICIENT_POINTS`; `403 NOT_CONTRACT_TARGET`; `409 CANNOT_ACCEPT_OWN_CONTRACT` / `INVALID_CONTRACT_STATE` |
| CON-10 | `POST /api/v1/contracts/{id}/delete` | Sí | sin cuerpo | `204`; solo admin del grupo, en cualquier estado. Si sigue abierto, en curso o en votación se cancela antes con devolución de la fianza; si ya terminó no mueve puntos. Después el reto da `404` y sale de listas, fama y tramposos. `403 NOT_GROUP_ADMIN`; `409 INVALID_CONTRACT_STATE` si cambió a la vez |
| CON-07 | `POST /api/v1/contracts/{id}/reject` | Sí | sin cuerpo, o `{ "version": n }` | `200` reto `cancelled` con `closed_reason: "rejected"`; solo el retado; `409` si ya no está `open` |
| EVI-03 | `GET /api/v1/contracts/{id}/evidence` | Sí | — | `200` evidencias aprobadas con `url` (CDN para fotos) |
| VOT-01 | `GET /api/v1/me/votes/pending` | Sí | `limit`, `cursor` | `200` retos que me toca votar (`contract`, `voting_ends_at`) |
| VOT-02 | `PUT /api/v1/contracts/{id}/votes` | Sí | `vote` (`legit`\|`cheat`), `comment?` (≤140) | `200 { status, votes_cast, jurors_assigned, needs_admin }`; `403 NOT_JUROR`; `409 ALREADY_VOTED` |
| VOT-03 | `GET /api/v1/contracts/{id}/votes/summary` | Sí | — | `200` cuántos votaron/faltan, `i_am_juror`, `i_voted`, `admin_can_resolve` |
| VOT-04 | `POST /api/v1/contracts/{id}/votes/resolve` | Sí (admin) | `outcome` (`fulfilled`\|`cheating`) | `200` resultado; `403 NOT_GROUP_ADMIN`; `409 VOTING_NOT_FINISHED` |
| VOT-05 | `GET /api/v1/contracts/{id}/result` | Sí | — | `200` resultado con votos revelados y `bond_movement`; `409` si sigue abierto |
| PTS-01 | `GET /api/v1/groups/{gid}/points/me` | Sí | `type?`, `limit`, `cursor` | `200 { balance, movements[] }` |
| PTS-02 | `GET /api/v1/groups/{gid}/points/ranking` | Sí | `limit` | `200` lista con `position`, `nickname`, `points_balance` |
| COM-01 | `GET /api/v1/groups/{gid}/commitments` | Sí | `role` (`debo`\|`me-deben`), `status?`, `limit`, `cursor` | `200` compromisos con `debtor`, `creditor`, `description` |
| COM-03 | `POST /api/v1/commitments/{id}/complete` | Sí (acreedor) | — | `200` `completed`; `409 INVALID_COMMITMENT_STATE` |
| COM-04 | `POST /api/v1/commitments/{id}/request-complete` | Sí (deudor) | — | `200` `completion_requested` |
| NOT-01 | `GET /api/v1/notifications` | Sí | `unread?`, `limit`, `cursor` | `200` avisos; `meta.unread_count` para el globito |
| NOT-02 | `PATCH /api/v1/notifications/{id}/read` | Sí | — | `200` aviso con `read: true` |
| NOT-03 | `POST /api/v1/notifications/read-all` | Sí | — | `200 { updated }` |
| ACH-01 | `GET /api/v1/groups/{gid}/fame` | Sí | `limit`, `cursor` | `200` retos cumplidos con `executor`, `photos[]`, `links[]` |
| AUTH-05 | `POST /api/v1/auth/verify-email` | No | `token` (del deep link `pactogg://auth/verify-email?token=...` o del código del correo) | `200 { email_verified: true }`; `400 INVALID_OR_EXPIRED_TOKEN` |
| AUTH-05 | `POST /api/v1/auth/verify-email/resend` | Sí | — | `202`; `409 EMAIL_ALREADY_VERIFIED`; `429` (3 por hora) |
| AUTH-06 | `POST /api/v1/auth/forgot-password` | No | `email` | **Siempre** `202` (no revela si la cuenta existe) |
| AUTH-07 | `POST /api/v1/auth/reset-password` | No | `token` (deep link `pactogg://auth/reset-password?token=...`), `new_password` (12–128) | `200`; cierra todas las sesiones → manda a iniciar sesión; `400 INVALID_OR_EXPIRED_TOKEN`; `422 PASSWORD_COMPROMISED` |
| — | `POST /api/v1/users/me/password` | Sí | `current_password`, `new_password`, `device_id?` | `200` **sesión nueva** (guarda los tokens nuevos); `422 INVALID_CREDENTIALS`; `422 PASSWORD_COMPROMISED`; `409 PASSWORD_NOT_SET` (cuenta de Google) |
| USR-05 | `GET /api/v1/users/{id}` | Sí | — | `200` apodo, avatar, `stats` con `word_index` (sin correo); `403 NO_SHARED_GROUP`; `404` |
| USR-07 | `POST /api/v1/users/me/consent` | Sí | `version` | `200 { version, accepted_at }`; `400` si no es la vigente |
| CON-04 | `PATCH /api/v1/contracts/{id}` | Sí (retador) | `version` (obligatoria), `game?`, `condition?`, `reward?`, `deadline?`, `bond_required?` | `200` reto con `version + 1`; `403 NOT_CONTRACT_OWNER`; `409` si ya lo aceptaron o la versión cambió |
| CON-05 | `DELETE /api/v1/contracts/{id}?version=n` | Sí (retador) | — | `204` (queda `cancelled`); `409` si ya lo aceptaron |
| AUD-01 | `GET /api/v1/groups/{gid}/audit` | Sí (admin) | `entity?`, `entity_id?`, `limit`, `cursor` | `200` historial (acción, quién, cuándo, hash) |
| NOT-04 | `DELETE /api/v1/notifications/{id}` | Sí | — | `204`; `404` si no es tuyo |
| DEV-01 | `PUT /api/v1/devices/me` | Sí | `fcm_token`, `platform` (`android`), `app_version?` | `200` dispositivo |
| DEV-02 | `DELETE /api/v1/devices/me?fcm_token=` | Sí | — | `204` (sin `fcm_token` borra todos) |
| DEV-03 | `GET` / `PATCH /api/v1/devices/me/preferences` | Sí | `retos?`, `votos?`, `torneos?`, `compromisos?` (booleanos) | `200` preferencias |

Dominios de enlace permitidos: youtube.com, youtu.be, twitch.tv, clips.twitch.tv, medal.tv, streamable.com (HTTPS obligatorio).

## 5. Ejemplo rápido

```bash
API=https://52-3-200-211.sslip.io
curl -s -X POST $API/api/v1/auth/login -H 'Content-Type: application/json' \
  -d '{"email":"<tu-correo>","password":"<tu-contraseña>"}'
```

## 6. Lo que todavía NO existe

Desde la v0.12.0 ya están todos los endpoints. Lo único pendiente es conectar el modelo de IA de CON-08: mientras no se configure, ese endpoint responde `503 AI_UNAVAILABLE` y la app debe ofrecer escribir el reto a mano. El push ya está en la API, pero no enviará nada hasta que se configure la cuenta de servicio de Firebase en el servidor. La lista completa (~90 endpoints) está en `CRUD_y_Endpoints_PactoGG.xlsx`. Mientras tanto, simúlenlos en la app con datos falsos detrás del repositorio.

## 7. Reglas que la app debe respetar

- **Push (Firebase):** al iniciar sesión, y en cada `onNewToken` de FCM, llama `PUT /devices/me`. Al cerrar sesión, `DELETE /devices/me?fcm_token=...` **antes** de `/auth/logout`. El push trae `data.type` y, según el caso, `data.contract_id` / `data.group_id` / `data.commitment_id` para abrir la pantalla correcta. Usa el canal de notificaciones `pactogg_default`. El aviso también queda en el centro de notificaciones aunque el usuario apague ese tipo de push.
- **Verificación de correo:** después del registro con correo muestra "Revisa tu correo". Registra los deep links `pactogg://auth/verify-email` y `pactogg://auth/reset-password` y, si no abren, deja pegar el código. Cuando el backend active la verificación obligatoria, crear o unirse a un grupo sin verificar da `403 EMAIL_NOT_VERIFIED`: ofrece "Reenviar correo".

- Límite de peticiones: `429 RATE_LIMITED` (reintentar con espera).
- Los puntos no son dinero: nada de símbolos de moneda en `reward`.
- La primera evidencia pasa el reto a `voting`; máximo 3 evidencias (`409 EVIDENCE_LIMIT_REACHED`).
- No puedes retarte a ti mismo: `422 INVALID_TARGET`.
- Estados de un reto: `open` → `in_progress` (al aceptarlo; se descuenta la fianza) → `voting` (primera evidencia) → `fulfilled` / `cheating`; también `expired` y `cancelled`. Para un reto a todo el grupo, cualquiera menos el retador puede aceptarlo; si es a una persona, solo esa persona acepta o rechaza.
- Muestra el saldo de `my_points` y deshabilita "Aceptar" si es menor que `bond_required` (el backend igual responde `402`).
- **Idempotency-Key obligatoria** en `POST /contracts/{id}/accept`, `PUT /contracts/{id}/votes` y `POST /contracts/{id}/votes/resolve`: genera un UUID por acción del usuario y reúsalo si reintentas (por red caída). Sin cabecera → `400 IDEMPOTENCY_KEY_REQUIRED`; el reintento devuelve la misma respuesta con `Idempotent-Replayed: true`.
- Para lanzar retos el grupo necesita **al menos 3 miembros** (`409 GROUP_TOO_SMALL`). Jurados configurables de 1 a 7; consenso de 0.50 a 1.0.
- **Jurado:** al subir la primera evidencia el reto pasa a `voting` y se eligen jurados al azar (3 por defecto, nunca el retador ni quien cumple). Con la primera votación ya no se aceptan más evidencias. Consenso = 66 % de los votos emitidos con quórum de la mitad de los jurados (con 3 jurados, 2 iguales cierran). Dura 48 h; si no hay quórum se extiende 24 h una vez (`vote_extended`) y luego decide un admin que **no sea parte** del reto (`403 ADMIN_IS_PARTY`) en 48 h; si nadie decide, el reto queda `cancelled` y se devuelve la fianza. En empate decide un admin neutral o, si no hay, se agrega un jurado extra una vez. Votar fuera de plazo → `409 VOTING_CLOSED`.
- **Al cerrar:** `fulfilled` devuelve la fianza **más un premio igual a la fianza** a quien aceptó y crea un compromiso (el retador le debe la recompensa); `cheating` pasa la fianza al retador. Si vence la fecha límite sin evidencia, el reto pasa a `expired` y la fianza va al retador. Refresca `points/me` y `commitments` después de votar.
- **Resultado (`/result`):** los comentarios se muestran **sin** decir qué jurado votó.
- **Avisos:** consulta `GET /notifications?unread=true` al abrir la app (y cada cierto tiempo) para el globito; los tipos vienen en `type` (`contract_received`, `contract_accepted`, `vote_requested`, `vote_expiring`, `vote_extended`, `vote_tie`, `contract_resolved`, `contract_expired`, `contract_cancelled`, `commitment_completion_requested`, `commitment_completed`). Se guardan 30 días. Push nativo todavía no.
- Un refresh token que se reutiliza (ya rotado) cierra **todas** las sesiones: manda al usuario a iniciar sesión.
- Cuerpos JSON de más de 1 MB → `413 PAYLOAD_TOO_LARGE`. Las respuestas vienen comprimidas con gzip si mandas `Accept-Encoding: gzip` (OkHttp lo hace solo).
- Las listas pueden tardar hasta 30–60 s en reflejar cambios de **otras** personas (caché); tus propias acciones se ven al instante.
- Moderación de fotos: se aceptan capturas de juego con armas, sangre o explosiones; se rechazan desnudos, símbolos de odio, contenido perturbador y gore real (`422 CONTENT_REJECTED` con `details.labels`). Muestra un aviso claro y deja elegir otra foto.

## Cambios 0.8.1 (2026-11-06)

- `POST /groups`: el nombre (2–40) pasa por moderación. Si se rechaza → `422 CONTENT_REJECTED`; muestra "Elige otro nombre". Si responde `503`, ofrece reintentar.
- `POST /groups/{gid}/contracts` y `PATCH /contracts/{id}`: ahora también se modera el **juego**; mismo `422 CONTENT_REJECTED`.
- `PUT /devices/me`: máximo 5 celulares por cuenta; al registrar el sexto se quita el que lleva más tiempo sin usarse. No hay error nuevo.
- `POST /auth/logout` con `all=true` ya quita todos los dispositivos de push en el servidor; con logout normal sigan llamando `DELETE /devices/me?fcm_token=` antes de salir.
- `GET /health/ready`: 200 si la API y la base responden, 503 si la base no. `/health` sigue igual.
- Próximo (spec 005): `POST /groups/{gid}/contracts/parse` con `{ "phrase" }` (máx. 300) devuelve un borrador; errores `422 AI_PARSE_FAILED`, `429`, `503 AI_UNAVAILABLE` → ofrecer escribir a mano. Al lanzar, `source: "voice"` y `original_phrase`.

## Cambios 0.9.0 (2026-11-06)

- **Administración del grupo** (solo `admin`): `PATCH /groups/{id}` (nombre y ajustes), `POST /groups/{id}/invite-code/regenerate`, `PATCH /groups/{id}/invite-code` `{ active }`, `PATCH /groups/{id}/members/{uid}` `{ role }`, `DELETE /groups/{id}/members/{uid}` (expulsar). `DELETE /groups/{id}` solo el creador. Errores: `403 NOT_GROUP_ADMIN / NOT_GROUP_OWNER`, `409 CANNOT_MODIFY_OWNER`.
- **Miembro:** `GET /groups/{id}/members/me` (rol y saldo) y `DELETE /groups/{id}/members/me` (salir; el creador recibe `409 OWNER_CANNOT_LEAVE` hasta pasar el liderazgo). **MEM-07:** `POST /groups/{id}/owner` con `{"user_id"}` pasa el liderazgo a otro miembro (solo el creador); responde el grupo con el nuevo `owner_id` y después ya puede salir. Al salir o ser expulsado se cancelan sus retos activos y se devuelven las fianzas; si vuelve con el código, recupera su saldo.
- **Borrar cuenta:** `DELETE /users/me` con cuerpo `{ "password": "…", "confirm": "ELIMINAR" }` → `204`. Después borra los tokens del celular y manda a la pantalla de inicio.
- **Reportes:** `POST /reports` `{ group_id, target_type: evidence|comment|user, target_id, reason }` → `201` (`409 ALREADY_REPORTED` si repite; 10 por hora). Admin: `GET /groups/{gid}/reports`, `POST /reports/{id}/resolve` `{ action: dismiss|remove_content }`, `DELETE /groups/{gid}/content/{evidence|comment}/{id}`.
- **Bloqueos:** `POST` / `DELETE /users/{id}/block` → `204`. `GET /users/me/blocks` → ids que bloqueaste (para mostrar Desbloquear solo con ellos). Si te bloquearon, retar directamente a esa persona da `403 BLOCKED_BY_USER`.
- **Detalles:** `GET /points/movements/{id}`, `GET /commitments/{id}`, `GET /groups/{gid}/commitments/summary` → `{ debo, me_deben }`, `GET /groups/{gid}/ranking` → `{ king, items }` (`king` no viene si hay empate).
- Avisos nuevos: `group_role_changed`, `group_member_removed`, `group_owner_transferred`.

## Cambios 0.10.0 (2026-11-10)

- **Evidencias (spec 007):**
  - `PUT /contracts/{id}/evidence/{eid}` reemplaza tu evidencia (mismo cuerpo que EVI-02) mientras no haya votos → `200`.
  - `DELETE /evidence/{eid}` la borra → `204`. Si era la única, el reto vuelve a `in_progress` y desaparece de los votos pendientes del jurado.
  - Con al menos un voto, las dos dan `409 VOTING_STARTED`. Si no eres el autor, `403 NOT_EVIDENCE_OWNER`.
- **Muro de la Fama:** `POST /evidence/{eid}/save-fame` guarda una foto de un reto cumplido → `200` con `saved_in_fame: true`. Se puede repetir sin error. Si el reto no está cumplido, `409`; si es un enlace, `422`. Las fotos que no se guardan se borran a los 30 días (dejan de salir en `GET /contracts/{id}/evidence` y en la Fama). Muestra la fecha con `expires_at`, que no viene en fotos guardadas ni en enlaces.
- **Muro de la Vergüenza:** `GET /groups/{gid}/shame?limit&cursor` lista retos con trampa (`cheating`) o vencidos (`expired`), con `label` (texto corto para la tarjeta), `executor`, `game`, `condition` y `closed_at`. No trae fotos ni comentarios.
- **Logros:** `GET /users/{id}/achievements` devuelve `[{ type: badge|streak|trophy, code, name, description, earned_at, … }]`. Por ahora: `primer_reto`, `racha_3`, `racha_5`, `racha_10` y `campeon_torneo` (este último llega con torneos). Si no comparten grupo, `404`.
- **Índice de Palabra:** `stats.word_index` ya se calcula y deja de valer 50 para todos.
  - Suma: +4 por reto cumplido, +2 por compromiso cumplido en 7 días y +1 por voto que coincide con el jurado (máximo +10).
  - Resta: −12 por trampa, −5 por reto aceptado que venció y −4 por compromiso con más de 7 días pendiente.
  - Siempre queda entre 0 y 100.
  - Refresquen el perfil después de votar o de confirmar un compromiso.
- **Aviso nuevo:** `commitment_overdue` se manda al deudor una sola vez cuando un compromiso lleva más de 7 días pendiente. Abre el compromiso con `data.commitment_id`.
- **Borradores sin conexión:** `POST /groups/{gid}/contracts` y `POST /contracts/{id}/evidence` (solo enlace) aceptan un `Idempotency-Key` **opcional**. Guarden la clave con el borrador y reenvíen con la misma: el reintento devuelve el mismo reto (`Idempotent-Replayed: true`) en lugar de crear otro.
- **`updated_at`** ahora viene también en miembros (`GET /groups/{id}/members`), compromisos y `GET /users/me`. Úsenlo para saber si su copia local está vieja: siempre gana el servidor.
- **Moderación en español:** condición, recompensa, juego, nombre de grupo, apodo y comentarios con groserías comunes en español dan `422 CONTENT_REJECTED`. La lista está en el servidor.

## Cambios 0.11.0 (2026-11-11) — Torneos, parte 1 (spec 010)

**Cómo funciona:** un grupo organiza el torneo y otros grupos se inscriben como equipos. Cada partida es 1 contra 1 entre un representante de cada grupo, por eliminación directa.

- **Crear:** `POST /groups/{gid}/tournaments` con `{ game, max_groups: 4|8|16, entry_points: 0..500, scheduled_at }` → `201`.
  - Solo puede crearlo un administrador del grupo. Su grupo queda inscrito y él paga la inscripción de su saldo.
  - La respuesta trae `code` (6 letras): ese código se comparte por fuera de la app (WhatsApp, Discord) a los otros grupos.
  - Un grupo solo puede organizar un torneo abierto o en curso a la vez (`409 TOURNAMENT_ALREADY_ACTIVE`). Sin saldo, `402`.
- **Ver con el código:** `GET /tournaments/{code}` muestra una vista previa a cualquiera con sesión, para decidir si inscribe a su grupo.
- **Detalle:** `GET /tournaments/{id}` es solo para miembros de grupos inscritos (si no, `403`).
  - Trae `groups: [{ group_id, name, member_count, is_organizer }]`, `prize_pool`, `status` y `bracket`.
  - `code` solo llega al organizador y a administradores inscritos mientras está `open`.
- **Inscribirse:** `POST /tournaments/{code}/join` con `{ group_id }` y la cabecera `Idempotency-Key` (obligatoria) → `200`.
  - Solo un administrador de ese grupo, que paga de su saldo en ese grupo.
  - También sirve `POST /tournaments/{id}/join` con `{ group_id, code }`. Si el código está mal, `404`.
  - Errores: `402` sin saldo, `409 ALREADY_IN_TOURNAMENT`, `409 TOURNAMENT_FULL`, `409 TOURNAMENT_NOT_OPEN`, `409 PLAYER_IN_OTHER_GROUP` (alguien del equipo ya juega con otro grupo inscrito).
  - `players` (opcional, también al crear): `user_id` de quienes juegan por el grupo. Sin lista juegan todos los miembros activos. Solo reportan, confirman o disputan quienes están en el equipo; el organizador puede arbitrar si no está en ninguno de los dos equipos.
- **Salir:** `DELETE /tournaments/{id}/join?group_id=…` → `204` y se devuelve la inscripción. Solo funciona antes de iniciar. El grupo organizador no puede salir (`409 ORGANIZER_GROUP_CANNOT_LEAVE`); tiene que cancelar.
- **Editar:** `PATCH /tournaments/{id}` con `{ game?, scheduled_at?, max_groups? }`. Solo el organizador y solo en `open`; si no, `409`.
- **Cancelar:** `POST /tournaments/{id}/cancel`. Solo el organizador. Todos recuperan su inscripción y les llega el aviso `tournament_cancelled`.
- **Iniciar:** `POST /tournaments/{id}/start`. Solo el organizador, con al menos 2 grupos (si no, `409 NOT_ENOUGH_GROUPS`).
  - Sortea el orden y arma el bracket. Si faltan grupos para llenar 4, 8 o 16 lugares, los que no tienen rival pasan solos a la siguiente ronda (`status: "bye"`).
  - Avisa a todos con `tournament_started`.
- **Bracket:** `GET /tournaments/{id}/bracket` → `{ size, rounds, matches: [...] }`.
  - Cada partida trae `round`, `position`, `p1_group_id`, `p2_group_id`, `status` y `next_match_id`.
  - Para dibujarlo: `round` es la columna y `position` el orden de arriba a abajo.
- **Una partida:** `GET /matches/{id}`.
- **Mi siguiente partida:** `GET /me/matches/next` → `{ match, my_group_id, opponent_group_id, game, scheduled_at }`, o `{ "data": null }` si no hay ninguna (por ejemplo, si tu grupo pasó por bye y espera rival).
- **Puntos:** inscribirse resta puntos con un movimiento `tournament_entry` negativo. Salir o cancelar devuelve con un `tournament_entry` positivo. Se ve en `GET /groups/{id}/points?type=tournament_entry`.
- **Todavía no:** reportar resultado, confirmar, disputar, premio al campeón e invitar grupos desde la app. Ya llegaron en la 0.12.0 (abajo).

## Cambios 0.11.1 (2026-11-11) — El administrador puede cancelar un reto (Q-022)

- **Cancelar:** `POST /contracts/{id}/cancel` con `{ reason }` (de 5 a 140 caracteres) → `200` con el reto en `cancelled`.
  - Solo un administrador del grupo, y solo si el reto está en `open` o `in_progress`. Sirve, por ejemplo, para un reto imposible.
  - Quien lo aceptó recupera la fianza completa (movimiento `bond_release`) y no pierde racha ni Índice de Palabra.
  - Al retador y a quien aceptó les llega el aviso `contract_cancelled`, con el motivo.
- **Errores:**
  - `403 NOT_GROUP_ADMIN` si no eres administrador.
  - `409 ADMIN_IS_PARTICIPANT` si tú aceptaste ese reto (lo tiene que cancelar otro administrador).
  - `409` si ya está en votación o terminado.
  - `422` si el motivo es muy corto, muy largo o no pasa la moderación.
- **En la app:** muestren el botón "Cancelar reto" solo a administradores, en retos `open` o `in_progress`, y pidan el motivo. Este endpoint es distinto de `DELETE /contracts/{id}`, con el que quien publicó el reto lo cancela antes de que alguien lo acepte.

## Cambios 0.12.0 (2026-11-12) — Torneos, parte 2, y contrato por voz (specs 010 y 005)

### Partidas

- **Reportar:** `POST /matches/{id}/report` en `multipart/form-data` con `file` (foto del resultado: JPEG, PNG o WebP, máx. 5 MB), `p1_score` y `p2_score` (0–999) → `200` con la partida en `reported`.
  - Lo puede hacer cualquier miembro de uno de los dos grupos. Esa persona queda como representante de su grupo.
  - Si eres de los dos grupos, manda también `group_id` para decir por cuál juegas. `winner_group_id` es opcional y debe coincidir con el marcador.
  - No hay empates: `422 TIE_NOT_ALLOWED` (repitan la partida). La foto pasa por moderación (`422 CONTENT_REJECTED`).
  - `409` si ya la reportaron, si falta el rival o si el torneo no está en curso.
  - Al grupo rival le llega `tournament_match_reported`.
- **Confirmar:** `POST /matches/{id}/confirm` → `200` en `confirmed`. Solo alguien del grupo rival (`403 NOT_MATCH_PLAYER`; quien reportó recibe `403 CANNOT_CONFIRM_OWN_REPORT`). El ganador aparece en su lugar de la siguiente partida.
- **Disputar:** `POST /matches/{id}/dispute` con `{ reason }` (5–140, moderado) → `200` en `disputed`. Solo el grupo rival. Al organizador le llega `tournament_match_disputed`.
- **Resolver (organizador):** `POST /matches/{id}/resolve` con `{ winner_group_id, reason? }`.
  - Sirve si hay disputa, si el reporte lleva 24 h sin respuesta (antes, `409 REPORT_TOO_RECENT`) o por abandono (nadie reportó).
  - Si uno de sus grupos juega esa partida, `409 ORGANIZER_PLAYS_MATCH`. Si no es el organizador, `403 NOT_TOURNAMENT_ORGANIZER`.
  - A los dos grupos les llega `tournament_match_resolved`. `resolution` dice cómo se cerró: `confirmed_by_rival`, `resolved_dispute`, `resolved_no_answer` o `abandonment`.
- **Detalle:** `GET /matches/{id}` ahora trae `screenshot_url` (la foto, válida 15 min), `reported_by_group_id`, `dispute_reason`, `resolution` y `confirmed_at`.
- **En la app:** al grupo que reportó muéstrenle "Esperando al rival". Al grupo rival, los botones "Confirmar" y "Disputar" con la foto. Al organizador, "Resolver" en partidas `disputed`, `reported` con más de 24 h o `pending`.

### Final y premio

- Cuando se confirma o resuelve la final, el torneo pasa a `finished` con `winner_group_id`.
- La bolsa se reparte en partes iguales entre quienes jugaron por el grupo campeón (reportaron, confirmaron o disputaron en alguna partida). Si sobra, se lo lleva el primero que jugó. Si nadie del campeón jugó (ganó solo por resoluciones del organizador), la bolsa va a quien pagó su inscripción.
- Cada uno ve un movimiento `tournament_prize` en `GET /groups/{id}/points` y recibe el trofeo `campeon_torneo`. A todos los grupos les llega `tournament_finished`.

### Invitar grupos

- `POST /tournaments/{id}/invite` con `{ group_ids: [...] }` → `200 { invited, skipped: [{ group_id, reason }], code }`. Solo el organizador y con el torneo `open`.
- Solo se avisa (`tournament_invite`, con el código) a los administradores de grupos donde el organizador también es miembro. Los demás salen en `skipped` con `not_member`: a ellos compártanles el `code` por fuera de la app. También `already_joined` y `not_found`.

### Cancelación automática

- Si se borra un grupo y un torneo en curso se queda con menos de 2 grupos, el torneo se cancela solo (`cancel_reason: "not_enough_groups"`), se devuelven las inscripciones y llega `tournament_cancelled`.

### Contrato por voz (CON-08)

- La app transcribe la voz en el celular (SpeechRecognizer o ML Kit) y manda solo el texto. **Nunca manden audio.**
- `POST /groups/{gid}/contracts/parse` con `{ phrase }` (1–300 caracteres) → `200` con un borrador que la persona revisa:
  `{ target_type, target_id?, target_nickname?, game, condition, reward, missing_fields, rival_unmatched, members?, cached }`.
  - Si el rival no coincide con nadie del grupo: `target_type: "group"`, `rival_unmatched: true` y `members: [{ id, nickname }]` para que la persona elija.
  - Los campos que vienen vacíos están en `missing_fields` (por ejemplo `game`, o `reward` si mencionaba dinero): pídanlos en el formulario.
- Después se lanza con CON-01 de siempre, agregando `source: "voice"` y `original_phrase` (la frase, máx. 300). Con `source: "manual"`, `original_phrase` no se manda (si se manda, `422`). La respuesta del reto ahora trae `source` y `original_phrase`.
- **Errores:**
  - `403 NOT_GROUP_MEMBER`.
  - `422 VALIDATION_ERROR` si la frase está vacía o es muy larga.
  - `422 AI_PARSE_FAILED` si no se entendió: pidan decirlo de otra forma o escribirlo.
  - `429 RATE_LIMITED`: 5 por minuto y 20 por día; respeten la cabecera `Retry-After`.
  - `503 AI_UNAVAILABLE`: la IA no está conectada o no respondió. **Ofrezcan siempre escribir el reto a mano.**
- **Estado:** el endpoint ya está en la API, pero falta conectar el modelo. Hasta entonces responde `503 AI_UNAVAILABLE`, así que pueden programar ya el flujo y el plan B.
