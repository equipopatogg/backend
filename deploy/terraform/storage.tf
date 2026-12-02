resource "aws_s3_bucket" "evidence" {
  bucket        = var.s3_bucket_name
  force_destroy = var.s3_force_destroy

  tags = { Name = "${local.name_prefix}-evidence" }
}

resource "aws_s3_bucket_ownership_controls" "evidence" {
  bucket = aws_s3_bucket.evidence.id

  rule {
    object_ownership = "BucketOwnerEnforced"
  }
}

resource "aws_s3_bucket_public_access_block" "evidence" {
  bucket                  = aws_s3_bucket.evidence.id
  block_public_acls       = true
  block_public_policy     = true
  ignore_public_acls      = true
  restrict_public_buckets = true
}

resource "aws_s3_bucket_versioning" "evidence" {
  bucket = aws_s3_bucket.evidence.id

  versioning_configuration {
    status = "Enabled"
  }
}

# Spec 007-R10 (CLARIFICACION #53): las fotos de evidencias se borran a los 30 días.
# Las fotos guardadas en el Muro de la Fama se copian a fame/ (EVI-06) y quedan fuera de esta regla.
# Con el versionado activo, las versiones anteriores y las marcas de borrado se eliminan al día siguiente
# para que una foto borrada no se quede guardada como versión antigua.
resource "aws_s3_bucket_lifecycle_configuration" "evidence" {
  bucket = aws_s3_bucket.evidence.id

  rule {
    id     = "evidencias-30-dias"
    status = "Enabled"

    filter {
      prefix = "evidence/"
    }

    expiration {
      days = 30
    }

    noncurrent_version_expiration {
      noncurrent_days = 1
    }
  }

  rule {
    id     = "limpiar-versiones-borradas"
    status = "Enabled"

    filter {}

    noncurrent_version_expiration {
      noncurrent_days = 1
    }

    expiration {
      expired_object_delete_marker = true
    }

    abort_incomplete_multipart_upload {
      days_after_initiation = 1
    }
  }

  depends_on = [aws_s3_bucket_versioning.evidence]
}

# C21: con enable_cmk las fotos nuevas se cifran con la llave propia; las anteriores siguen con SSE-S3 hasta que venzan.
resource "aws_s3_bucket_server_side_encryption_configuration" "evidence" {
  bucket = aws_s3_bucket.evidence.id

  rule {
    apply_server_side_encryption_by_default {
      sse_algorithm     = var.enable_cmk ? "aws:kms" : "AES256"
      kms_master_key_id = var.enable_cmk ? aws_kms_key.main[0].arn : null
    }
    bucket_key_enabled = var.enable_cmk
  }
}

resource "aws_s3_bucket_policy" "evidence_tls_only" {
  bucket = aws_s3_bucket.evidence.id

  policy = jsonencode({
    Version = "2012-10-17"
    Statement = [
      {
        Sid       = "DenyInsecureTransport"
        Effect    = "Deny"
        Principal = "*"
        Action    = "s3:*"
        Resource = [
          aws_s3_bucket.evidence.arn,
          "${aws_s3_bucket.evidence.arn}/*"
        ]
        Condition = {
          Bool = { "aws:SecureTransport" = "false" }
        }
      },
      {
        Sid       = "AllowCloudFrontRead"
        Effect    = "Allow"
        Principal = { Service = "cloudfront.amazonaws.com" }
        Action    = "s3:GetObject"
        Resource  = "${aws_s3_bucket.evidence.arn}/*"
        Condition = {
          StringEquals = { "AWS:SourceArn" = aws_cloudfront_distribution.evidence.arn }
        }
      }
    ]
  })

  depends_on = [aws_s3_bucket_public_access_block.evidence]
}

resource "aws_ecr_repository" "api" {
  name                 = var.ecr_repository_name
  image_tag_mutability = "MUTABLE"

  image_scanning_configuration {
    scan_on_push = true
  }

  encryption_configuration {
    encryption_type = "AES256"
  }

  tags = { Name = "${local.name_prefix}-api" }
}

resource "aws_ecr_lifecycle_policy" "api" {
  repository = aws_ecr_repository.api.name

  policy = jsonencode({
    rules = [{
      rulePriority = 1
      description  = "Expirar imágenes sin tag después de 14 días."
      selection = {
        tagStatus   = "untagged"
        countType   = "sinceImagePushed"
        countUnit   = "days"
        countNumber = 14
      }
      action = { type = "expire" }
    }]
  })
}

resource "aws_cloudwatch_log_group" "api" {
  name              = "/aws/ec2/${local.name_prefix}/api"
  retention_in_days = var.log_retention_days
  kms_key_id        = var.enable_cmk ? aws_kms_key.main[0].arn : null

  tags = { Name = "${local.name_prefix}-api-logs" }

  depends_on = [aws_kms_key.main]
}
