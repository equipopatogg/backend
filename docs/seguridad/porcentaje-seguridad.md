# Porcentaje de seguridad — PactoGG Backend

Fecha: 2026-11-27. Versión: 1.1.0. Nivel objetivo: **OWASP ASVS 4.0.3 nivel 2** (`constitution.md`).

**Cómo se calcula:** igual que en el móvil. % seguridad = controles que **cumplen** con evidencia automática ÷ controles aplicables × 100; un control **parcial** vale 0.5 y un **riesgo aceptado** vale 0 aunque esté justificado ([riesgos-aceptados.md](riesgos-aceptados.md)).

## Resultado

| Capítulo ASVS | Controles | Cumple | Parcial | Riesgo aceptado |
|---|---|---|---|---|
| V1 Arquitectura | 3 | 3 | 0 | 0 |
| V2 Autenticación | 5 | 5 | 0 | 0 |
| V3 Sesión | 4 | 4 | 0 | 0 |
| V4 Control de acceso | 4 | 4 | 0 | 0 |
| V5 Validación y codificación | 5 | 5 | 0 | 0 |
| V6 Criptografía | 2 | 1 | 0 | 1 |
| V7 Errores y registros | 3 | 2 | 1 | 0 |
| V8 Protección de datos | 3 | 3 | 0 | 0 |
| V9 Comunicaciones | 2 | 1 | 1 | 0 |
| V12 Archivos | 3 | 3 | 0 | 0 |
| V13 API | 3 | 3 | 0 | 0 |
| V14 Configuración | 3 | 2 | 0 | 1 |
| **Total** | **40** | **36** | **2** | **2** |

**% seguridad = (36 + 2 × 0.5) ÷ 40 = 92.5 %.**

**Vulnerabilidades críticas abiertas: 0** como criterio de compuerta (`quality-gate`): ninguna prueba en rojo, Trivy sin CRITICAL/HIGH corregibles, Semgrep sin ERROR, Dockle sin FATAL, Gitleaks sin secretos, Checkov sin fallas.

## Detalle

| ID | Control | Evidencia | Estado |
|---|---|---|---|
| V1.1 | Monolito modular con capas (endpoints delgados, servicios, repositorios) | `AGENTS.md` §3, `Pactogg.Api/Modules` | Cumple |
| V1.2 | Toda ruta declara autorización explícita | `EndpointAuthorizationSweepTests.EveryApiEndpoint_DeclaresAnExplicitAuthorizationDecision` | Cumple |
| V1.3 | Secretos fuera del repositorio (SSM SecureString) | Gitleaks, `deploy/terraform/parameters.tf` | Cumple |
| V2.1 | Contraseñas de 12 a 128 caracteres | `MassAssignmentTests.Register_WithShortPassword_Returns422` | Cumple |
| V2.2 | Argon2id con sal aleatoria | `PasswordHasherTests` | Cumple |
| V2.3 | Bloqueo tras 5 fallos y límite por IP | `SessionSecurityTests.RepeatedFailures_LockTheAccountEvenWithTheRightPassword`, `RateLimitTests.Login_IsLimitedPerIpBeforeCheckingThePassword` | Cumple |
| V2.4 | Mismo error para correo inexistente y contraseña mala (y mismo trabajo de Argon2) | `SessionSecurityTests.WrongPassword_AndUnknownEmail_GiveTheSameAnswer` | Cumple |
| V2.5 | Tokens de un solo uso, con caducidad y guardados como hash | `OneTimeTokenStoreTests` | Cumple |
| V3.1 | Access token corto (15 min) con `jti` | `JwtTokenServiceTests`, `JwtTamperingTests.TokenWithoutJti_IsRejected` | Cumple |
| V3.2 | Refresh rotativo y detección de reuso | `SessionSecurityTests.ReusingARotatedToken_RevokesTheWholeFamily` | Cumple |
| V3.3 | Logout revoca access y refresh; "cerrar en todos lados" | `JwtTamperingTests.AccessToken_IsRevokedRightAfterLogout`, `SessionSecurityTests.LogoutEverywhere_ClosesOtherDevices` | Cumple |
| V3.4 | Firma, emisor, audiencia y vigencia validados; `alg:none` rechazado | `JwtTamperingTests` (13) | Cumple |
| V4.1 | Anti-IDOR por grupo | `GroupIdorTests`, `ContractIdorTests` | Cumple |
| V4.2 | Acciones de administrador solo para administradores | `RoleEscalationTests` | Cumple |
| V4.3 | Perfiles solo entre personas con grupo en común | `ProfilePrivacyTests.StrangersProfile_IsNotVisible` | Cumple |
| V4.4 | Sin asignación masiva de campos privilegiados | `MassAssignmentTests` | Cumple |
| V5.1 | Validación declarativa de cada DTO (422) | `ValidationFilter`, `MassAssignmentTests` | Cumple |
| V5.2 | Inyección NoSQL bloqueada (`$`, `.`) | `InjectionAndPayloadTests` (12) | Cumple |
| V5.3 | Moderación de texto (Comprehend + lista local) antes de guardar | `TextModerationPolicyTests`, `TextModerationEdgeTests`, `BlockedTermsMatcherTests`, `UploadAndModerationTests.InappropriateContractText_IsRejected` | Cumple |
| V5.4 | Sin dinero en retos | `ContractRulesTests`, `ContractRulesMoneyTests`, `UploadAndModerationTests.MoneyInTheReward_IsRejected` | Cumple |
| V5.5 | Salida de IA validada con esquema cerrado | `DraftSchemaValidatorTests` | Cumple |
| V6.1 | Primitivas estándar (HMAC-SHA256, SHA-256, Argon2id, RNG criptográfico) | `JwtTokenServiceTests`, `OneTimeTokenStoreTests` | Cumple |
| V6.2 | Llaves de cifrado propias (CMK) | — | Riesgo aceptado (RA-04: costo) |
| V7.1 | Errores estándar sin trazas, con `request_id` | `HeadersAndErrorsTests.UnauthorizedError_UsesTheStandardFormatWithRequestId`, `ApiErrorTests` | Cumple |
| V7.2 | Logs sin contraseñas, tokens ni frases | `Spec005ContractDraftTests.AC13_LogsDoNotContainThePhrase`, Semgrep | Cumple |
| V7.3 | Auditoría de la cuenta AWS (CloudTrail) | Historial de eventos de 90 días; trail bloqueado por SCP | Parcial (RA-02) |
| V8.1 | Eliminar cuenta borra o anonimiza datos personales | `DeleteAccountTests`, `SessionSecurityTests.DeletedAccount_CannotLogInOrRefresh` | Cumple |
| V8.2 | Respuestas sin correo ajeno, hash ni tokens | `ProfilePrivacyTests` | Cumple |
| V8.3 | `no-store` en respuestas de autenticación | `SessionSecurityTests.AuthResponses_AreNotCached` | Cumple |
| V9.1 | API solo por HTTPS (Caddy + Let's Encrypt, TLS 1.2+, HSTS) | `deploy/terraform/user_data.sh.tftpl`, smoke y ZAP | Cumple |
| V9.2 | CDN de evidencias con TLS 1.2 mínimo | CloudFront sin dominio propio fija TLSv1 | Parcial (RA-01) |
| V12.1 | Tipo de imagen comprobado por los bytes, no por la cabecera | `UploadAndModerationTests.TextFileDisguisedAsPng_IsRejectedByContent`, `ImageProcessorTests` | Cumple |
| V12.2 | Tamaño máximo antes de procesar | `UploadAndModerationTests.OversizedImage_IsRejectedBeforeModeration` | Cumple |
| V12.3 | Imagen moderada antes de guardar; lo rechazado nunca llega a S3 | `UploadAndModerationTests.InappropriateImage_IsNeverStored`, `ImageModerationPolicyTests` | Cumple |
| V13.1 | Contrato OpenAPI de todas las operaciones | `ContractTest`, `docs/matriz-pruebas-endpoints.md` (97/97) | Cumple |
| V13.2 | Límite de peticiones por IP y por usuario | `RateLimitTests` | Cumple |
| V13.3 | Cuerpo JSON ≤ 1 MB y paginación acotada | `InjectionAndPayloadTests.JsonBodyOverOneMegabyte_Returns413`, `ListQueryTests` | Cumple |
| V14.1 | Cabeceras de seguridad en toda respuesta | `HeadersAndErrorsTests`, `SecurityHeadersTests` | Cumple |
| V14.2 | Imagen de contenedor parchada y sin hallazgos HIGH | Trivy + Dockle en `docker-build-scan-push`; `apt-get upgrade` en el `Dockerfile` | Cumple |
| V14.3 | WAF delante de la CDN | — | Riesgo aceptado (RA-03: costo) |

## Pruebas por tipo (2026-11-27)

| Tipo | Métodos `[Fact]`/`[Theory]` |
|---|---|
| Unitarias (`UnitTest`) | 123 |
| Seguridad (`SecurityTest`) | 108 |
| Integración (`IntegrationTest`) | 112 |
