# C21 (ASVS 6.4): llave propia de KMS con rotación anual para el bucket de evidencias, los parámetros SSM
# y los logs de CloudWatch. Se paga con créditos de AWS (~1 USD/mes); enable_cmk = false vuelve a las llaves de AWS.
# ECR conserva AES256: cambiar su cifrado recrea el repositorio y borra las imágenes (riesgos-aceptados.md RA-04).

resource "aws_kms_key" "main" {
  count = var.enable_cmk ? 1 : 0

  description             = "${local.name_prefix} datos en reposo (S3, SSM, CloudWatch Logs)"
  enable_key_rotation     = true
  rotation_period_in_days = 365
  deletion_window_in_days = 30

  policy = jsonencode({
    Version = "2012-10-17"
    Statement = [
      {
        Sid       = "AdministracionDeLaCuenta"
        Effect    = "Allow"
        Principal = { AWS = "arn:${data.aws_partition.current.partition}:iam::${data.aws_caller_identity.current.account_id}:root" }
        Action    = "kms:*"
        Resource  = "*"
      },
      {
        Sid       = "CloudWatchLogs"
        Effect    = "Allow"
        Principal = { Service = "logs.${var.aws_region}.amazonaws.com" }
        Action = [
          "kms:Encrypt*",
          "kms:Decrypt*",
          "kms:ReEncrypt*",
          "kms:GenerateDataKey*",
          "kms:Describe*"
        ]
        Resource = "*"
        Condition = {
          ArnLike = {
            "kms:EncryptionContext:aws:logs:arn" = "arn:${data.aws_partition.current.partition}:logs:${var.aws_region}:${data.aws_caller_identity.current.account_id}:log-group:*"
          }
        }
      },
      {
        Sid       = "CloudFrontLeeEvidencias"
        Effect    = "Allow"
        Principal = { Service = "cloudfront.amazonaws.com" }
        Action    = ["kms:Decrypt"]
        Resource  = "*"
        Condition = {
          StringEquals = {
            "AWS:SourceArn" = aws_cloudfront_distribution.evidence.arn
          }
        }
      }
    ]
  })

  tags = { Name = "${local.name_prefix}-cmk" }
}

resource "aws_kms_alias" "main" {
  count = var.enable_cmk ? 1 : 0

  name          = "alias/${local.name_prefix}"
  target_key_id = aws_kms_key.main[0].key_id
}
