# Modelo de amenazas — PactoGG Backend

Fecha: 2026-12-01. Responsable: David Montoya (Backend). Método: **STRIDE** por frontera de confianza. Revisión: antes de cada versión mayor o cuando cambie la infraestructura.

Cubre el control **C01** (ASVS 1.1.2: modelo de amenazas por cambio de diseño). Cada amenaza tiene su control y la prueba o archivo que lo demuestra.

## 1. Sistema y fronteras de confianza

```
App Android ──HTTPS──▶ Caddy (gateway, 443) ──▶ API .NET (2 instancias) ──▶ MongoDB Atlas
                                                     │                     ├─▶ Redis (gateway)
                                                     │                     ├─▶ S3 privado ──▶ CloudFront + WAF ──▶ App
                                                     │                     ├─▶ Rekognition / Comprehend
                                                     │                     ├─▶ Groq (borrador por voz)
                                                     │                     └─▶ Firebase (push), Pwned Passwords
GitHub Actions ──OIDC──▶ AWS (ECR, SSM, Terraform)
```

| Frontera | Qué cruza | Quién está del otro lado |
|---|---|---|
| F1 Internet → Caddy | Peticiones de la app | Cualquiera (no confiable) |
| F2 Caddy → API | Tráfico ya en TLS terminado | Solo el gateway (grupo de seguridad) |
| F3 API → servicios externos | Datos de usuarios, fotos, texto | Proveedores con credenciales del rol IAM o llaves en SSM |
| F4 CloudFront → App | Fotos de evidencias | Cualquiera con la URL |
| F5 CI/CD → AWS | Imágenes y cambios de infraestructura | GitHub Actions por OIDC |

## 2. Activos

Cuentas y contraseñas (hash Argon2id), tokens de sesión, puntos virtuales y su historial, fotos de evidencias, votos del jurado, auditoría encadenada por hash, secretos de infraestructura (SSM).

## 3. Amenazas STRIDE y controles

| # | STRIDE | Amenaza | Control | Evidencia |
|---|---|---|---|---|
| T01 | Suplantación | Fuerza bruta o relleno de credenciales | Bloqueo tras 5 fallos, límite por IP, mismo error y mismo trabajo para correo inexistente | `SessionSecurityTests`, `RateLimitTests` |
| T02 | Suplantación | Contraseña filtrada en otro sitio | Lista local + Pwned Passwords por k-anonimato (C05) | `BreachedPasswordCheckerTests`, `PasswordPolicyTests` |
| T03 | Suplantación | Token JWT falsificado, `alg:none` o reutilizado | Firma, emisor, audiencia, `jti`, revocación en Redis, refresh rotativo con detección de reuso | `JwtTamperingTests`, `SessionSecurityTests` |
| T04 | Suplantación | Cuenta falsa para entrar a grupos y votar | Correo verificado obligatorio en producción (C33) | `AccountFlowTests`, `SecureDefaultsTests` |
| T05 | Manipulación | Cambiar puntos, roles o estado desde el cliente | DTOs cerrados, campos desconocidos rechazados, reglas en servidor | `MassAssignmentTests`, `ContractRulesTests` |
| T06 | Manipulación | Inyección NoSQL (`$`, `.`) | Middleware que rechaza esas claves | `InjectionAndPayloadTests` |
| T07 | Manipulación | Archivo disfrazado de imagen | Tipo por bytes, recodificación sin EXIF, tamaño máximo | `UploadAndModerationTests`, `ImageProcessorTests` |
| T08 | Manipulación | Alterar el historial de un reto | Auditoría encadenada por hash, sin borrado (C23) | `MongoAuditService`, `AuditQueryServiceTests` |
| T09 | Repudio | “Yo no voté” / “yo no acepté” | Auditoría por acción con actor y `request_id` | `ProfileContractAuditPushTests` |
| T10 | Divulgación | IDOR entre grupos o contratos | Pertenencia activa al grupo en cada consulta | `GroupIdorTests`, `ContractIdorTests` |
| T11 | Divulgación | Fotos expuestas en S3 | Bucket privado, OAC, URL firmada corta, CMK propia (C21) | `storage.tf`, `cdn.tf`, `kms.tf` |
| T12 | Divulgación | Trazas o secretos en errores y logs | Errores estándar sin trazas, logs sin PII ni tokens | `HeadersAndErrorsTests`, Semgrep |
| T13 | Divulgación | SSRF con enlaces de evidencia | Solo HTTPS, lista de dominios, sin descargar el enlace | `EvidenceUrlValidatorTests` |
| T14 | Denegación | Inundación de peticiones a la API | Límite por IP y por usuario en Redis | `RateLimitTests` |
| T15 | Denegación | Inundación o bots contra la CDN | WAF con reglas administradas, IP anónimas y límite por IP (C29) | `waf.tf` |
| T16 | Denegación | Cuerpos enormes o listas sin fin | JSON ≤ 1 MB, paginación acotada | `InjectionAndPayloadTests`, `ListQueryTests` |
| T17 | Elevación | Miembro actúa como administrador | Roles admin/owner verificados en servidor | `RoleEscalationTests` |
| T18 | Elevación | Ruta nueva sin autorización | Barrido de todas las rutas: 401 sin token | `EndpointAuthorizationSweepTests` |
| T19 | Elevación | Cadena de suministro (paquete o imagen con CVE) | SCA, SBOM, Trivy, Dockle, Dependabot, compuerta | `backend-ci-cd.yml` |
| T20 | Elevación | Robo de credenciales de despliegue | OIDC sin llaves estáticas, secretos solo en SSM cifrado con CMK | `iam.tf`, `parameters.tf`, Gitleaks |
| T21 | Divulgación | Tráfico en claro | Solo 443 con TLS 1.2+ y HSTS; sin puerto 80 (C32) | `security.tf`, `user_data.sh.tftpl` |
| T22 | Manipulación | Salida de la IA con campos inventados | Esquema cerrado y validación del borrador | `DraftSchemaValidatorTests` |

## 4. Riesgo residual

- **RA-01** CloudFront con TLSv1 mientras no haya dominio propio: solo sirve fotos ya moderadas con URL firmada.
- **RA-02** CloudTrail apagado por la SCP de la organización: queda el historial de 90 días.
- El resto de excepciones está en [riesgos-aceptados.md](riesgos-aceptados.md).

## 5. Cuándo actualizar

Al agregar un servicio externo, una ruta pública nueva, un tipo de archivo o un cambio de red. El PR que lo haga agrega o ajusta la fila de STRIDE correspondiente.
