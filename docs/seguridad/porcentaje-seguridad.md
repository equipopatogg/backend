# Porcentaje de seguridad — PactoGG Backend

Fecha: 2026-12-01. Versión: 1.2.0 (.NET 10 LTS). Nivel objetivo: **OWASP ASVS 4.0.3 nivel 2** y **OWASP API Security Top 10 2023** (`constitution.md`).

**Cómo se calcula:** igual que en el móvil. % = controles que **cumplen** con evidencia ÷ controles aplicables × 100. Un control **parcial** vale 0.5. Un **riesgo aceptado** vale 0 aunque esté justificado ([riesgos-aceptados.md](riesgos-aceptados.md)).

## Resultado

| Medición | Controles | Cumple | Parcial | Riesgo aceptado | No implementado | % |
|---|---|---|---|---|---|---|
| **DevSecOps** (matriz C01–C40 de la auditoría) | 40 | 39 | 0 | 1 | 0 | **97.5 %** |
| **ASVS nivel 2** por capítulo | 45 | 43 | 2 | 0 | 0 | **97.8 %** |

- DevSecOps: 39 ÷ 40 = **97.5 %** (antes 78.75 %). Solo queda C31 (TLS 1.2 en CloudFront sin dominio propio).
- ASVS: (43 + 2 × 0.5) ÷ 45 = **97.8 %** (antes 92.5 % con 40 controles).

**Vulnerabilidades críticas abiertas: 0.** La compuerta (`quality-gate`) exige: ninguna prueba en rojo, CodeQL y Semgrep sin ERROR ni WARNING nuevos, Trivy sin CRITICAL/HIGH corregibles, Dockle sin FATAL, Gitleaks sin secretos, Checkov sin fallas y **DAST con ZAP sin alertas de riesgo Alto antes de desplegar**.

## Cambios del 2026-12-01 (de 78.75 % a 97.5 %)

| Control | Antes | Ahora | Qué se hizo |
|---|---|---|---|
| C01 Modelo de amenazas | Parcial | Cumple | [modelo-de-amenazas.md](modelo-de-amenazas.md) (STRIDE, 22 amenazas con control y evidencia) |
| C05 Contraseñas filtradas | No implementado | Cumple | `BreachedPasswordChecker`: lista local, patrones triviales, correo/apodo dentro y Pwned Passwords por k-anonimato → `422 PASSWORD_COMPROMISED` en registro, cambio y restablecimiento |
| C21 CMK propia | Riesgo aceptado | Cumple | `kms.tf`: llave con rotación anual para S3, SSM y CloudWatch Logs (créditos de AWS) |
| C23 Retención 12 meses | No implementado | Cumple | CloudWatch a 365 días, bucket de logs con vencimiento a 365 días, auditoría encadenada sin borrado |
| C29 WAF | Riesgo aceptado | Cumple | `waf.tf`: reglas comunes, entradas maliciosas (Log4j), reputación e IP anónimas, límite por IP y logs |
| C32 Puerto 80 | Riesgo aceptado | Cumple | Caddy con TLS-ALPN-01; el grupo de seguridad ya no abre el 80 |
| C33 Correo verificado | Parcial | Cumple | `RequireVerifiedEmail=true` en `appsettings.json` y forzado en producción en `Program.cs` (un parámetro de SSM ya no lo apaga) |
| C36 Flow Logs y logs de acceso | Riesgo aceptado | Cumple | `access_logs.tf`: VPC Flow Logs, logs de acceso de S3 y CloudFront |
| C38 Compuerta DevSecOps | Parcial | Cumple | Semgrep bloquea WARNING nuevos; DAST con ZAP dentro de la compuerta antes del despliegue (`dast-ci`) |

## Matriz DevSecOps (C01–C40)

| ID | Control | Evidencia | Estado |
|---|---|---|---|
| C01 | Arquitectura modular y modelo de amenazas | `AGENTS.md` §3, [modelo-de-amenazas.md](modelo-de-amenazas.md) | Cumple |
| C02 | Deny-by-default y política de autorización de respaldo | `Program.cs` (FallbackPolicy), `EndpointAuthorizationSweepTests` | Cumple |
| C03 | CORS cerrado por lista de orígenes | `appsettings.json` `Cors`, `Program.cs` | Cumple |
| C04 | Argon2id y contraseñas de 12 a 128 | `Argon2PasswordHasher`, `AuthDtos`, `PasswordHasherTests` | Cumple |
| C05 | Contraseñas contra listas filtradas | `BreachedPasswordChecker`, `BreachedPasswordCheckerTests` (15), `PasswordPolicyTests` (6) | Cumple |
| C06 | Bloqueo tras 5 fallos y respuesta genérica | `AuthService`, `RedisLoginAttemptStore`, `SessionSecurityTests` | Cumple |
| C07 | Refresh rotativo con detección de reuso | `AuthService`, `SessionSecurityTests.ReusingARotatedToken_RevokesTheWholeFamily` | Cumple |
| C08 | JWT: firma, emisor, audiencia, `jti` y revocación | `JwtTokenService`, `JwtTamperingTests` (13) | Cumple |
| C09 | Logout individual y en todos los dispositivos | `AuthService`, `SessionSecurityTests.LogoutEverywhere_ClosesOtherDevices` | Cumple |
| C10 | Google OIDC con firma, emisor, audiencia y `email_verified` | `GoogleTokenValidator`, `GoogleTokenValidatorTests` | Cumple |
| C11 | Tokens de verificación y recuperación de un solo uso | `OneTimeTokenStore`, `OneTimeTokenStoreTests` | Cumple |
| C12 | Sesión compartida en Redis, revocación que falla cerrada | `RedisTokenRevocationStore`, `TokenRevocationTests` | Cumple |
| C13 | Eliminación de cuenta completa | `AccountDeletionService`, `DeleteAccountTests` | Cumple |
| C14 | Barrido de rutas: 401 sin token o con token falsificado | `EndpointAuthorizationSweepTests` | Cumple |
| C15 | Pertenencia activa al grupo y roles admin/owner | `GroupAccess`, `RoleEscalationTests` | Cumple |
| C16 | Anti-IDOR de evidencias | `EvidenceService`, `ContractIdorTests` | Cumple |
| C17 | DTOs explícitos y campos desconocidos rechazados | `ValidationFilter`, `MassAssignmentTests` | Cumple |
| C18 | Claves NoSQL `$`/`.` rechazadas y JSON ≤ 1 MB | `NoSqlKeyValidationMiddleware`, `InjectionAndPayloadTests` | Cumple |
| C19 | Límites de subida, MIME por bytes y recodificación sin EXIF | `ImageProcessor`, `UploadAndModerationTests` | Cumple |
| C20 | Secretos en SSM SecureString e IAM acotado | `parameters.tf`, `iam.tf`, Gitleaks | Cumple |
| C21 | CMK propia de KMS | `kms.tf` (rotación anual), `storage.tf`, `parameters.tf` | Cumple |
| C22 | Errores sin trazas, `request_id`, logs sin secretos | `ErrorHandlingMiddleware`, `HeadersAndErrorsTests` | Cumple |
| C23 | Retención de auditoría y logs de 12 meses | `variables.tf` (`log_retention_days = 365`, `log_bucket_retention_days = 365`), `SecureDefaultsTests` | Cumple |
| C24 | S3 privado, OAC, solo TLS, versionado y ciclo de vida | `storage.tf`, `cdn.tf` | Cumple |
| C25 | URLs firmadas cortas para leer evidencias | `S3ObjectStorage`, `EvidenceService` | Cumple |
| C26 | Límite de peticiones en Redis por IP y usuario | `RedisRateLimitMiddleware`, `RateLimitTests` | Cumple |
| C27 | Idempotencia en acciones sensibles | `IdempotencyMiddleware`, `JuryFlowTests` | Cumple |
| C28 | SSRF: HTTPS, lista de dominios, sin descargar enlaces | `EvidenceUrlValidator`, `EvidenceUrlEdgeTests` | Cumple |
| C29 | WAF en CloudFront | `waf.tf`, `cdn.tf` (`web_acl_id`) | Cumple |
| C30 | API por HTTPS con Caddy y Let's Encrypt | `user_data.sh.tftpl`, smoke | Cumple |
| C31 | TLS 1.2 mínimo en CloudFront | Sin dominio propio CloudFront fija TLSv1 | Riesgo aceptado (RA-01) |
| C32 | Sin puertos innecesarios abiertos (80) | `security.tf` (solo 443), Caddy con TLS-ALPN-01 | Cumple |
| C33 | Correo verificado para grupos y jurado | `appsettings.json`, `Program.cs` (PostConfigure en producción), `AccountFlowTests`, `SecureDefaultsTests` | Cumple |
| C34 | Moderación antes de guardar fotos y texto | `AwsModerationService`, `UploadAndModerationTests` | Cumple |
| C35 | Observabilidad: salud, alarmas y SNS | `monitoring.tf`, `/health`, `/health/ready` | Cumple |
| C36 | VPC Flow Logs y logs de acceso S3/CloudFront | `access_logs.tf`, `cdn.tf` (`logging_config`) | Cumple |
| C37 | Inventario y contrato OpenAPI verificado | `api/openapi.yaml`, `ContractTest` | Cumple |
| C38 | DevSecOps con compuerta (SAST, SCA, SBOM, secretos, IaC, imagen y DAST) | `backend-ci-cd.yml`: `sast`, `semgrep`, `sca`, `secrets`, `iac`, `dast-ci` → `quality-gate` | Cumple |
| C39 | Consumo seguro de APIs externas | `GoogleTokenValidator`, `DraftSchemaValidator`, `PwnedPasswordsClient` (k-anonimato, falla abierta con tiempo máximo) | Cumple |
| C40 | Versionado semántico y registro de cambios | `CHANGELOG.md`, `Memoria.md`, `GET /` | Cumple |

## ASVS nivel 2 por capítulo

| Capítulo ASVS | Controles | Cumple | Parcial | Riesgo aceptado |
|---|---|---|---|---|
| V1 Arquitectura | 4 | 4 | 0 | 0 |
| V2 Autenticación | 7 | 7 | 0 | 0 |
| V3 Sesión | 4 | 4 | 0 | 0 |
| V4 Control de acceso | 4 | 4 | 0 | 0 |
| V5 Validación y codificación | 5 | 5 | 0 | 0 |
| V6 Criptografía | 2 | 2 | 0 | 0 |
| V7 Errores y registros | 5 | 4 | 1 | 0 |
| V8 Protección de datos | 3 | 3 | 0 | 0 |
| V9 Comunicaciones | 2 | 1 | 1 | 0 |
| V12 Archivos | 3 | 3 | 0 | 0 |
| V13 API | 3 | 3 | 0 | 0 |
| V14 Configuración | 3 | 3 | 0 | 0 |
| **Total** | **45** | **43** | **2** | **0** |

| ID | Control | Evidencia | Estado |
|---|---|---|---|
| V1.1 | Monolito modular con capas | `AGENTS.md` §3, `Pactogg.Api/Modules` | Cumple |
| V1.2 | Toda ruta declara autorización explícita | `EndpointAuthorizationSweepTests` | Cumple |
| V1.3 | Secretos fuera del repositorio | Gitleaks, `parameters.tf` | Cumple |
| V1.4 | Modelo de amenazas | [modelo-de-amenazas.md](modelo-de-amenazas.md) | Cumple |
| V2.1 | Contraseñas de 12 a 128 caracteres | `MassAssignmentTests.Register_WithShortPassword_Returns422` | Cumple |
| V2.2 | Argon2id con sal aleatoria | `PasswordHasherTests` | Cumple |
| V2.3 | Bloqueo tras 5 fallos y límite por IP | `SessionSecurityTests`, `RateLimitTests` | Cumple |
| V2.4 | Mismo error y mismo trabajo para correo inexistente | `SessionSecurityTests.WrongPassword_AndUnknownEmail_GiveTheSameAnswer` | Cumple |
| V2.5 | Tokens de un solo uso, con caducidad y como hash | `OneTimeTokenStoreTests` | Cumple |
| V2.6 | Contraseñas filtradas o triviales rechazadas | `BreachedPasswordCheckerTests`, `PasswordPolicyTests` | Cumple |
| V2.7 | Correo verificado para acciones de grupo | `AccountFlowTests`, `SecureDefaultsTests` | Cumple |
| V3.1 | Access token de 15 min con `jti` | `JwtTokenServiceTests`, `JwtTamperingTests` | Cumple |
| V3.2 | Refresh rotativo y detección de reuso | `SessionSecurityTests` | Cumple |
| V3.3 | Logout revoca access y refresh | `JwtTamperingTests`, `SessionSecurityTests` | Cumple |
| V3.4 | Firma, emisor, audiencia y vigencia; `alg:none` rechazado | `JwtTamperingTests` (13) | Cumple |
| V4.1 | Anti-IDOR por grupo | `GroupIdorTests`, `ContractIdorTests` | Cumple |
| V4.2 | Acciones de administrador solo para administradores | `RoleEscalationTests` | Cumple |
| V4.3 | Perfiles solo entre personas con grupo en común | `ProfilePrivacyTests` | Cumple |
| V4.4 | Sin asignación masiva | `MassAssignmentTests` | Cumple |
| V5.1 | Validación declarativa (422) | `ValidationFilter` | Cumple |
| V5.2 | Inyección NoSQL bloqueada | `InjectionAndPayloadTests` | Cumple |
| V5.3 | Moderación de texto antes de guardar | `TextModerationPolicyTests`, `UploadAndModerationTests` | Cumple |
| V5.4 | Sin dinero en retos | `ContractRulesMoneyTests` | Cumple |
| V5.5 | Salida de IA validada con esquema cerrado | `DraftSchemaValidatorTests` | Cumple |
| V6.1 | Primitivas estándar | `JwtTokenServiceTests`, `OneTimeTokenStoreTests` | Cumple |
| V6.2 | Llave de cifrado propia con rotación | `kms.tf` | Cumple |
| V7.1 | Errores estándar sin trazas | `HeadersAndErrorsTests`, `ApiErrorTests` | Cumple |
| V7.2 | Logs sin contraseñas, tokens ni frases | `Spec005ContractDraftTests.AC13_LogsDoNotContainThePhrase`, Semgrep | Cumple |
| V7.3 | Auditoría de la cuenta AWS (CloudTrail) | Historial de 90 días; trail bloqueado por SCP | Parcial (RA-02) |
| V7.4 | Retención de logs de 12 meses | `variables.tf`, `SecureDefaultsTests.LogRetention_IsTwelveMonths` | Cumple |
| V7.5 | Logs de red y de acceso | `access_logs.tf` | Cumple |
| V8.1 | Eliminar cuenta borra o anonimiza | `DeleteAccountTests` | Cumple |
| V8.2 | Respuestas sin datos ajenos | `ProfilePrivacyTests` | Cumple |
| V8.3 | `no-store` en autenticación | `SessionSecurityTests.AuthResponses_AreNotCached` | Cumple |
| V9.1 | API solo por HTTPS (TLS 1.2+, HSTS, sin puerto 80) | `user_data.sh.tftpl`, `security.tf`, ZAP | Cumple |
| V9.2 | CDN con TLS 1.2 mínimo | CloudFront sin dominio propio fija TLSv1 | Parcial (RA-01) |
| V12.1 | Tipo de imagen por los bytes | `UploadAndModerationTests`, `ImageProcessorTests` | Cumple |
| V12.2 | Tamaño máximo antes de procesar | `UploadAndModerationTests` | Cumple |
| V12.3 | Imagen moderada antes de guardar | `UploadAndModerationTests`, `ImageModerationPolicyTests` | Cumple |
| V13.1 | Contrato OpenAPI de todas las operaciones | `ContractTest`, `docs/matriz-pruebas-endpoints.md` | Cumple |
| V13.2 | Límite de peticiones | `RateLimitTests` | Cumple |
| V13.3 | Cuerpo ≤ 1 MB y paginación acotada | `InjectionAndPayloadTests`, `ListQueryTests` | Cumple |
| V14.1 | Cabeceras de seguridad | `HeadersAndErrorsTests`, `SecurityHeadersTests` | Cumple |
| V14.2 | Imagen parchada sin HIGH | Trivy + Dockle; `apt-get upgrade` en el `Dockerfile` | Cumple |
| V14.3 | WAF delante de la CDN | `waf.tf` | Cumple |

## Pruebas por tipo (2026-12-01)

| Tipo | Métodos `[Fact]`/`[Theory]` |
|---|---|
| Unitarias (`UnitTest`) | 146 |
| Seguridad (`SecurityTest`) | 114 |
| Integración (`IntegrationTest`) | 112 |
| Contrato (`ContractTest`) | 3 |
| Base de datos (`DatabaseTest`) | 1 |
| Rendimiento (`PerformanceTest`) | 2 |
| Mutación (`MutationTest`) | 1 |

Además: DAST con ZAP antes de desplegar (`dast-ci`) y después de desplegar (`zap-dast`), Checkov, Trivy, Dockle, Gitleaks, CodeQL, Semgrep y SBOM CycloneDX.
