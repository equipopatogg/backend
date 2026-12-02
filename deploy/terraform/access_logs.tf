# C36 (ASVS 7.1 / API9): VPC Flow Logs y logs de acceso de S3 y CloudFront en un bucket propio de registros.
# C23: se guardan 12 meses (log_bucket_retention_days) y después se borran solos.

resource "aws_s3_bucket" "logs" {
  #checkov:skip=CKV_AWS_18:Es el bucket destino de los logs de acceso; registrarse a sí mismo crearía un ciclo.
  #checkov:skip=CKV_AWS_145:Los logs de acceso de S3 solo se entregan a buckets con SSE-S3 (AES256), no con KMS.
  #checkov:skip=CKV_AWS_144:Replicación entre regiones fuera del alcance del proyecto.
  #checkov:skip=CKV2_AWS_62:Sin consumidores de eventos para los logs.
  bucket        = "${var.s3_bucket_name}-logs"
  force_destroy = var.s3_force_destroy

  tags = { Name = "${local.name_prefix}-logs" }
}

# CloudFront (logs estándar) escribe con una ACL de bucket; por eso el bucket de logs no puede desactivar las ACL.
resource "aws_s3_bucket_ownership_controls" "logs" {
  #checkov:skip=CKV2_AWS_65:CloudFront entrega sus logs estándar con ACL; el resto del proyecto usa BucketOwnerEnforced.
  bucket = aws_s3_bucket.logs.id

  rule {
    object_ownership = "BucketOwnerPreferred"
  }
}

resource "aws_s3_bucket_public_access_block" "logs" {
  bucket                  = aws_s3_bucket.logs.id
  block_public_acls       = true
  block_public_policy     = true
  ignore_public_acls      = true
  restrict_public_buckets = true
}

resource "aws_s3_bucket_versioning" "logs" {
  bucket = aws_s3_bucket.logs.id

  versioning_configuration {
    status = "Enabled"
  }
}

resource "aws_s3_bucket_server_side_encryption_configuration" "logs" {
  bucket = aws_s3_bucket.logs.id

  rule {
    apply_server_side_encryption_by_default {
      sse_algorithm = "AES256"
    }
  }
}

resource "aws_s3_bucket_lifecycle_configuration" "logs" {
  bucket = aws_s3_bucket.logs.id

  rule {
    id     = "logs-12-meses"
    status = "Enabled"

    filter {}

    expiration {
      days = var.log_bucket_retention_days
    }

    noncurrent_version_expiration {
      noncurrent_days = 1
    }

    abort_incomplete_multipart_upload {
      days_after_initiation = 1
    }
  }

  depends_on = [aws_s3_bucket_versioning.logs]
}

resource "aws_s3_bucket_policy" "logs" {
  bucket = aws_s3_bucket.logs.id
  policy = jsonencode({
    Version = "2012-10-17"
    Statement = [
      {
        Sid       = "SoloTLS"
        Effect    = "Deny"
        Principal = "*"
        Action    = "s3:*"
        Resource  = [aws_s3_bucket.logs.arn, "${aws_s3_bucket.logs.arn}/*"]
        Condition = {
          Bool = { "aws:SecureTransport" = "false" }
        }
      },
      {
        Sid       = "LogsDeAccesoS3"
        Effect    = "Allow"
        Principal = { Service = "logging.s3.amazonaws.com" }
        Action    = "s3:PutObject"
        Resource  = "${aws_s3_bucket.logs.arn}/s3-access/*"
        Condition = {
          StringEquals = { "aws:SourceAccount" = data.aws_caller_identity.current.account_id }
        }
      },
      {
        Sid       = "FlowLogsEscritura"
        Effect    = "Allow"
        Principal = { Service = "delivery.logs.amazonaws.com" }
        Action    = "s3:PutObject"
        Resource  = "${aws_s3_bucket.logs.arn}/vpc-flow/*"
        Condition = {
          StringEquals = {
            "aws:SourceAccount" = data.aws_caller_identity.current.account_id
            "s3:x-amz-acl"      = "bucket-owner-full-control"
          }
        }
      },
      {
        Sid       = "FlowLogsLectura"
        Effect    = "Allow"
        Principal = { Service = "delivery.logs.amazonaws.com" }
        Action    = "s3:GetBucketAcl"
        Resource  = aws_s3_bucket.logs.arn
        Condition = {
          StringEquals = { "aws:SourceAccount" = data.aws_caller_identity.current.account_id }
        }
      }
    ]
  })

  depends_on = [aws_s3_bucket_public_access_block.logs]
}

resource "aws_s3_bucket_logging" "evidence" {
  bucket        = aws_s3_bucket.evidence.id
  target_bucket = aws_s3_bucket.logs.id
  target_prefix = "s3-access/evidence/"

  depends_on = [aws_s3_bucket_policy.logs]
}

resource "aws_flow_log" "vpc" {
  vpc_id                   = aws_vpc.main.id
  traffic_type             = "ALL"
  log_destination_type     = "s3"
  log_destination          = "${aws_s3_bucket.logs.arn}/vpc-flow/"
  max_aggregation_interval = 600

  tags = { Name = "${local.name_prefix}-vpc-flow" }

  depends_on = [aws_s3_bucket_policy.logs]
}
