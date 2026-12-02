# C29 (API4 / ASVS 11): WAF de AWS delante de CloudFront. Reglas administradas (comunes, entradas maliciosas,
# reputación de IP, IP anónimas) y límite de peticiones por IP. Se paga con créditos de AWS (~10 USD/mes).
# Un WAF con alcance CLOUDFRONT solo se crea en us-east-1, que es la región del proyecto.

resource "aws_wafv2_web_acl" "cdn" {
  name        = "${local.name_prefix}-cdn"
  description = "Protege la CDN de evidencias."
  scope       = "CLOUDFRONT"

  default_action {
    allow {}
  }

  rule {
    name     = "reglas-comunes"
    priority = 10

    override_action {
      none {}
    }

    statement {
      managed_rule_group_statement {
        name        = "AWSManagedRulesCommonRuleSet"
        vendor_name = "AWS"
      }
    }

    visibility_config {
      cloudwatch_metrics_enabled = true
      metric_name                = "reglas-comunes"
      sampled_requests_enabled   = true
    }
  }

  rule {
    name     = "entradas-maliciosas"
    priority = 20

    override_action {
      none {}
    }

    statement {
      managed_rule_group_statement {
        name        = "AWSManagedRulesKnownBadInputsRuleSet"
        vendor_name = "AWS"
      }
    }

    visibility_config {
      cloudwatch_metrics_enabled = true
      metric_name                = "entradas-maliciosas"
      sampled_requests_enabled   = true
    }
  }

  rule {
    name     = "reputacion-ip"
    priority = 30

    override_action {
      none {}
    }

    statement {
      managed_rule_group_statement {
        name        = "AWSManagedRulesAmazonIpReputationList"
        vendor_name = "AWS"
      }
    }

    visibility_config {
      cloudwatch_metrics_enabled = true
      metric_name                = "reputacion-ip"
      sampled_requests_enabled   = true
    }
  }

  # Bloquea Tor y proxies anónimos; las IP de proveedores de hosting solo se cuentan (no se bloquean).
  rule {
    name     = "ip-anonimas"
    priority = 35

    override_action {
      none {}
    }

    statement {
      managed_rule_group_statement {
        name        = "AWSManagedRulesAnonymousIpList"
        vendor_name = "AWS"

        rule_action_override {
          name = "HostingProviderIPList"

          action_to_use {
            count {}
          }
        }
      }
    }

    visibility_config {
      cloudwatch_metrics_enabled = true
      metric_name                = "ip-anonimas"
      sampled_requests_enabled   = true
    }
  }

  rule {
    name     = "limite-por-ip"
    priority = 40

    action {
      block {}
    }

    statement {
      rate_based_statement {
        limit              = var.waf_rate_limit
        aggregate_key_type = "IP"
      }
    }

    visibility_config {
      cloudwatch_metrics_enabled = true
      metric_name                = "limite-por-ip"
      sampled_requests_enabled   = true
    }
  }

  visibility_config {
    cloudwatch_metrics_enabled = true
    metric_name                = "${local.name_prefix}-cdn"
    sampled_requests_enabled   = true
  }

  tags = { Name = "${local.name_prefix}-cdn-waf" }
}

# Los logs del WAF deben ir a un grupo cuyo nombre empiece con aws-waf-logs-.
resource "aws_cloudwatch_log_group" "waf" {
  name              = "aws-waf-logs-${local.name_prefix}"
  retention_in_days = var.log_retention_days
  kms_key_id        = var.enable_cmk ? aws_kms_key.main[0].arn : null

  tags = { Name = "${local.name_prefix}-waf-logs" }

  depends_on = [aws_kms_key.main]
}

resource "aws_wafv2_web_acl_logging_configuration" "cdn" {
  resource_arn            = aws_wafv2_web_acl.cdn.arn
  log_destination_configs = [aws_cloudwatch_log_group.waf.arn]

  redacted_fields {
    single_header {
      name = "authorization"
    }
  }
}
