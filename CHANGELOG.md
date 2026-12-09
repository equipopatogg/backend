# Cambios de la API PactoGG

Versión semántica (mayor.menor.parche). La versión de la API está en `GET /` y en la imagen Docker (etiqueta por SHA/fecha); la ruta pública es `/api/v1`. El detalle de cada versión y sus decisiones está en `Memoria.md` (sección 9).

## Sin publicar
- **Bloqueos (REP-06):** `GET /api/v1/users/me/blocks` devuelve los ids que bloqueó la cuenta; la app muestra "Desbloquear" solo con ellos.
- **Pasar el liderazgo del grupo (MEM-07):** `POST /api/v1/groups/{id}/owner` con `{"user_id"}`. El creador se lo pasa a otro miembro (queda como creador y administrador, con aviso `group_owner_transferred`) y después ya puede salir del grupo; antes recibía `409 OWNER_CANNOT_LEAVE` sin otra salida que eliminarlo.
- **Eliminar retos en cualquier estado (CON-10):** el administrador también puede eliminar retos abiertos, en curso o en votación; se cancelan primero con devolución de la fianza (`closed_reason` `deleted_by_admin`).
- **Moderación:** "gay", "homosexual", "lesbiana", "trans" y similares ya no cuentan como groserías: se cambian por "persona" antes de mandarse a Comprehend, que las marcaba como insulto. Los insultos ("joto", "maricón") siguen bloqueados por la lista local.
- **Fotos de perfil:** `avatar_url` se firma al leer (perfil, perfil público y miembros). La URL guardada al subirla estaba firmada con las credenciales temporales del servidor y dejaba de abrir a las pocas horas, así que la foto "desaparecía".
- **Torneo cancelado:** el aviso `tournament_cancelled` lleva el id del torneo en su clave; antes se deduplicaba por grupo y desde el segundo torneo cancelado del grupo ya no avisaba a los integrantes.
- **Eliminar retos terminados (CON-10):** `POST /api/v1/contracts/{id}/delete`. Un administrador del grupo quita del historial un reto cumplido, tramposo, vencido o cancelado; no mueve puntos ni rachas y la auditoría lo registra. Un reto activo se cancela primero (CON-09) y uno en votación espera al jurado.
- **Torneos, un equipo por persona (010-R5b):** al crear se fija cuántas personas juegan por equipo (`team_size`, desde 1 para uno contra uno) y al crear o inscribir se elige el equipo (`players`, exactamente ese número); si alguien ya juega con otro grupo inscrito, `409 PLAYER_IN_OTHER_GROUP` con su apodo. Solo el equipo reporta, confirma o disputa; el organizador puede arbitrar si no está en ninguno de los dos equipos. El detalle trae `player_count` y `playing` por grupo.
- **Torneos (TOR-06, TOR-07, TOR-05, 010-R16):** el índice único del historial de puntos ahora solo aplica a contratos (`ux_points_ledger_contract_ref_type_user`, el viejo se borra al arrancar). Antes, inscribir un segundo grupo del mismo administrador, salir y volver a entrar, o devolver la inscripción al salir o cancelar un torneo con puntos daba 500 (E11000). Un movimiento repetido ya nunca llega como 500 (se responde 409). Al eliminar un grupo con el torneo abierto: si participa, sale con devolución; si organiza, el torneo se cancela.
- **.NET 10 LTS:** el backend y las 7 suites de prueba pasan de `net8.0` a `net10.0` (.NET 8 perdió soporte el 2026-11-10). Imágenes `sdk:10.0`/`aspnet:10.0` (Ubuntu 24.04), C# 14, JwtBearer y Mvc.Testing 10.0.0, Serilog.AspNetCore 9.0.0. La CI instala también 8.0.x solo para herramientas globales.
- **Seguridad 97.5 % (DevSecOps C01–C40) y 97.8 % (ASVS):** contraseñas filtradas o triviales → `422 PASSWORD_COMPROMISED` (registro, cambio y restablecimiento; Pwned Passwords por k-anonimato); correo verificado obligatorio en producción; modelo de amenazas STRIDE; Semgrep bloquea WARNING nuevos y DAST con ZAP dentro de la compuerta (`dast-ci`).
- **Infraestructura (aplicar con `infra → apply`):** llave KMS propia con rotación (S3, SSM, CloudWatch), WAF en CloudFront, VPC Flow Logs y logs de acceso de S3/CloudFront, retención de 12 meses y gateway sin puerto 80 (Caddy con TLS-ALPN-01).
- Pruebas: 146 unitarias y 114 de seguridad (antes 123 y 108).
- Pruebas: 123 unitarias y 108 de seguridad (antes 51 y 9), organizadas por riesgo de OWASP API Security Top 10.
- `docs/seguridad/porcentaje-seguridad.md` (ASVS nivel 2: 92.5 %) y `docs/seguridad/owasp-api-top10.md`.
- `GET /` en `api/openapi.yaml`; matriz con 97 operaciones; `docs/endpoints.md` apunta al contrato vigente.
- Terraform: el trail de CloudTrail solo se crea con `enable_cloudtrail = true` (la SCP de la cuenta lo niega).
- Infraestructura: grupo de seguridad por defecto de la VPC sin reglas; Checkov deja de omitir CKV2_AWS_61 y CKV2_AWS_12 (ya cumplen); CKV2_AWS_32 queda como falso positivo documentado.
- `docs/seguridad/riesgos-aceptados.md`: cada excepción (TLSv1 de CloudFront, CloudTrail por SCP, WAF, CMK, logs) con motivo, control y cómo cerrarla.
- Carga real con NBomber contra la API desplegada (`PerformanceTest/DeployedLoadTests.cs`) y mutación con Stryker en el workflow `calidad-extendida.yml` (cada lunes y manual).
- Documentos alineados: el DAST con ZAP ya corre tras cada despliegue (`validation.md` y `plan-de-pruebas.md` decían lo contrario); `HANDOFF_CLAUDE.md` marcado como histórico.
- Se quitaron del repositorio las credenciales del usuario de prueba de producción.

## 1.0.0 — 2026-11-19
- Barrido de seguridad 401 sobre todas las rutas registradas y token falsificado; salud sin fugas.
- Pruebas unitarias de servicio para avisos, puntos, compromisos, Fama, reportes/bloqueos, reputación y auditoría.
- Revocación de tokens que falla cerrada sin Redis en producción.
- CloudTrail y alarmas de CloudWatch con aviso por SNS.
- Matriz endpoint → pruebas (`docs/matriz-pruebas-endpoints.md`).

## 0.14.0 — 2026-11-18
- Contrato por voz con Groq (`openai/gpt-oss-20b`).

## 0.13.0 — 2026-11-17
- Moderación de texto adaptada a videojuegos; foto de perfil moderada (USR-07).

## 0.12.x — 2026-11-12/13
- Torneos parte 2 y contrato por voz con adaptador de IA; despliegue solo `linux-x64`.

## 0.1.0 a 0.11.1 — 2026-10-30 a 2026-11-11
- Base SDD, autenticación, grupos, retos, evidencias, jurado, puntos, compromisos, avisos, torneos parte 1, Terraform y CI/CD. Ver `Memoria.md`.
