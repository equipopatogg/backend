# Plan de pruebas y casos de prueba — PactoGG Backend

**Versión:** 1.1.0 · **Fecha:** 2026-11-27 · **Responsable de calidad:** José G. · **Alcance:** API `Pactogg.Api` (97 operaciones: 94 en `/api/v1` + `GET /`, `/health` y `/health/ready`). La relación de cada endpoint con sus pruebas está en [matriz-pruebas-endpoints.md](matriz-pruebas-endpoints.md).

## 1. Estrategia

| Nivel | Proyecto | Qué cubre | Herramienta | Cuándo corre |
|---|---|---|---|---|
| Unitarias | `UnitTest` (123 métodos) | Reglas puras (bracket de torneo, consenso y quórum, paginación, formato de errores, esquema de la salida de IA, JWT y refresh, tokens de un solo uso, lista local de términos, recompensa sin dinero, enlaces, moderación de texto e imágenes, procesado de imágenes, Argon2, Google, votación, push, Índice de Palabra) y servicios por módulo con repositorios en memoria (avisos, puntos, compromisos, Fama, reportes/bloqueos, auditoría, revocación de tokens) | xUnit + FluentAssertions | Cada PR y push |
| Integración | `IntegrationTest` (112 métodos) | Flujos HTTP completos con la API en memoria (`WebApplicationFactory`) y repositorios falsos | xUnit | Cada PR y push |
| Seguridad | `SecurityTest` (108 métodos) | Barrido de las rutas registradas (401 sin token y con token falsificado, decisión explícita de autorización); JWT manipulado (firma, emisor, audiencia, vigencia, `alg:none`, sin `jti`, revocado); IDOR en grupos, retos, evidencias, votos y avisos; escalada de rol; asignación masiva; inyección NoSQL y cuerpos gigantes; sesión (bloqueo, reuso de refresh, logout); límite de peticiones; subida y moderación de imágenes y texto; privacidad de perfiles; cabeceras, CORS y errores. Mapa contra OWASP API Top 10 en `docs/seguridad/owasp-api-top10.md` | xUnit | Cada PR y push |
| Contrato | `ContractTest` | `api/openapi.yaml` y Swagger documentan las rutas | xUnit | Cada PR y push |
| Base de datos | `DatabaseTest` | Índices en un MongoDB real (Testcontainers) | xUnit + Docker | Si hay Docker |
| Mutación | `MutationTest` | Stryker.NET sobre `Modules`, `Common` e `Infrastructure` con umbral de corte 60 % (`stryker-config.json`) | Stryker (`dotnet stryker`) | Workflow `calidad-extendida.yml`: cada lunes y manual antes de cada versión |
| Rendimiento | `PerformanceTest` | Flujo base y presupuesto de latencia (200 peticiones concurrentes, p95 < 500 ms en memoria) en cada PR; carga real con NBomber contra la API en AWS (`DeployedLoadTests`: 90 peticiones en 60 s a `/health`, p95 < 800 ms y 0 errores) | xUnit + NBomber | Cada PR (en memoria) y `calidad-extendida.yml` (AWS) |
| SAST | — | CodeQL y Semgrep (C#, secretos, OWASP) | GitHub Actions | Cada PR |
| SCA / secretos | — | NuGet vulnerable, Trivy filesystem | GitHub Actions | Cada PR |
| Imagen | — | Trivy image, Dockle (CIS) | GitHub Actions | Cada PR |
| Smoke | — | `GET /health` tras desplegar | GitHub Actions | Push a `main` |
| DAST | — | OWASP ZAP API scan guiado por `api/openapi.yaml` contra la URL pública (job `zap-dast`, reporte `zap-report`) | ZAP 2.15 | Push a `main`, después del smoke |

**Criterio de salida:** 0 pruebas en rojo, 0 hallazgos CRITICAL/HIGH corregibles, 0 hallazgos Semgrep ERROR, 0 Dockle FATAL (compuerta `quality-gate`).

**Datos de prueba:** sintéticos (correos `user-<guid>@example.com`, apodos aleatorios). Nunca datos reales ni la base de producción.

## 2. Casos de prueba

### Cuentas y sesión (002)

| ID | Caso | Entrada | Resultado esperado | Automatizado en |
|---|---|---|---|---|
| CP-01 | Registro válido | correo nuevo, contraseña 12+, apodo, privacidad vigente | 201 con access y refresh | `CoreFlowTests` |
| CP-02 | Registro con campo desconocido | `{ ..., "$where": "1" }` | 400 `INVALID_INPUT` | `CoreFlowTests` |
| CP-03 | Login correcto / incorrecto | credenciales | 200 / 401 `INVALID_CREDENTIALS` | `FunctionalFlowTests` |
| CP-04 | Logout y reutilizar token | access revocado | 401 | `CoreFlowTests` |
| CP-05 | Google primera vez sin apodo | ID token válido | 422 `NICKNAME_REQUIRED` con correo | `GoogleAuthTests` |
| CP-06 | Google con apodo y privacidad | ID token + apodo | 201; segunda vez 200 | `GoogleAuthTests` |
| CP-07 | Google vincula correo existente | correo ya registrado | 200 con la misma cuenta | `GoogleAuthTests` |
| CP-08 | Google token falso / correo sin verificar | token inválido | 401 `INVALID_GOOGLE_TOKEN` | `GoogleAuthTests` |
| CP-09 | Google sin Client ID configurado | — | 503 `GOOGLE_AUTH_UNAVAILABLE` | `GoogleTokenValidatorTests` |
| CP-10 | Apodo libre / ocupado / inválido | `check-nickname` | true / false / 422 | `SocialFlowTests` |
| CP-11 | Cambiar apodo a uno ocupado o moderado | `PATCH /users/me` | 409 / 422 `CONTENT_REJECTED` | `SocialFlowTests` |

### Grupos y puntos (003)

| ID | Caso | Resultado esperado | Automatizado en |
|---|---|---|---|
| CP-20 | Crear grupo | 201 admin, 100 pts, código de 6 | `CoreFlowTests` |
| CP-21 | Unirse con código en minúsculas | 200 member, 100 pts, member_count 2 | `SocialFlowTests` |
| CP-22 | Unirse dos veces / código inexistente / formato inválido | 409 / 404 / 422 | `SocialFlowTests` |
| CP-23 | Grupo con 20 miembros | 409 `GROUP_FULL` | `SocialFlowTests` |
| CP-24 | Ajeno consulta grupo, miembros, puntos | 403 | `SocialFlowTests`, `JuryFlowTests` |
| CP-25 | Paginación de miembros con cursor | `has_more` y `next_cursor` correctos | `SocialFlowTests` |
| CP-26 | Saldo y movimientos; tipo inventado | lista del libro; 422 | `JuryFlowTests` |

### Retos, evidencias y jurado (004, 007, 008)

| ID | Caso | Resultado esperado | Automatizado en |
|---|---|---|---|
| CP-30 | Retarse a sí mismo | 422 `INVALID_TARGET` | `CoreFlowTests` |
| CP-31 | Aceptar el propio reto / dirigido a otro | 409 / 403 | `SocialFlowTests` |
| CP-32 | Aceptar sin saldo | 402 `INSUFFICIENT_POINTS`, saldo intacto | `SocialFlowTests` |
| CP-33 | Rechazar como retado | 200 `cancelled` + `rejected` | `SocialFlowTests` |
| CP-34 | Primera evidencia | reto en `voting`, 3 jurados sin retador ni ejecutor | `JuryFlowTests` |
| CP-35 | Enlace no HTTPS o dominio no permitido | 422 | `CoreFlowTests` |
| CP-36 | Cuarta evidencia | 409 `EVIDENCE_LIMIT_REACHED` | `CoreFlowTests` |
| CP-37 | Voto de no jurado / voto repetido | 403 `NOT_JUROR` / 409 `ALREADY_VOTED` | `JuryFlowTests` |
| CP-38 | 2 de 3 legítimo | `fulfilled`, fianza devuelta, compromiso creado | `JuryFlowTests` |
| CP-39 | Trampa | `cheating`, fianza al retador, sin compromiso | `JuryFlowTests` |
| CP-40 | Empate | `needs_admin`; solo admin resuelve | `JuryFlowTests` |
| CP-41 | Compromiso: pedir y confirmar | `completion_requested` → `completed`; repetir 409 | `JuryFlowTests` |
| CP-42 | Avisos: leer uno ajeno | 404; `read-all` deja 0 sin leer | `JuryFlowTests` |

### Seguridad transversal

| ID | Caso | Resultado esperado | Automatizado en |
|---|---|---|---|
| CP-50 | Cada ruta protegida sin token | 401 sin stack trace | `AuthorizationTests` (30+ rutas) |
| CP-51 | Token malformado | 401 | `AuthorizationTests` |
| CP-52 | Cabeceras de seguridad | `X-Content-Type-Options`, `X-Frame-Options`, etc. | `SecurityHeadersTests` |
| CP-53 | Imagen sin secretos locales | `.dockerignore` + Trivy secret scan | Pipeline |

### Infraestructura (001)

| ID | Caso | Resultado esperado | Dónde |
|---|---|---|---|
| CP-60 | `/health` tras desplegar | 200 `Healthy` por HTTPS | job `smoke` |
| CP-61 | `infra.yml` → `plan` | Sin errores | Actions (manual) |
| CP-62 | `infra.yml` → `destroy` sin `DESTRUIR` | Falla el guard, no borra nada | Actions (manual) |
| CP-63 | `mongo-init.js` dos veces | Sin errores ni duplicados | mongosh |

## 3. Cómo correr

```bash
dotnet test Pactogg.sln -c Release           # todas las suites
dotnet test IntegrationTest -c Release        # solo integración
```

En Visual Studio: **Prueba → Explorador de pruebas → Ejecutar todas**. Con Docker Desktop abierto también corre `DatabaseTest`.

## 4. Límites

Las pruebas de integración usan repositorios en memoria: no prueban transacciones reales de MongoDB, Redis, S3, Rekognition ni Comprehend; eso se verifica con el smoke, el DAST con ZAP, la carga con NBomber y pruebas manuales contra AWS. `DatabaseTest` se omite si el equipo no tiene Docker (en CI siempre hay).
