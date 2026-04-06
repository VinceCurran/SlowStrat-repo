terraform {
  required_providers {
    aws = {
      source  = "hashicorp/aws"
      version = "~> 5.0"
    }
  }
}

provider "aws" {
  region = var.aws_region
  profile = "default"
}

# ── IAM Role for EC2 instance (allows reading Secrets Manager) ──────────────────

resource "aws_iam_role" "slowstrat_ec2_role" {
  name = "slowstrat-ec2-role"

  assume_role_policy = jsonencode({
    Version = "2012-10-17"
    Statement = [
      {
        Action = "sts:AssumeRole"
        Effect = "Allow"
        Principal = {
          Service = "ec2.amazonaws.com"
        }
      }
    ]
  })
}

# Allow EC2 instance to read secrets from Secrets Manager
resource "aws_iam_role_policy" "slowstrat_secrets_policy" {
  name = "slowstrat-secrets-policy"
  role = aws_iam_role.slowstrat_ec2_role.id

  policy = jsonencode({
    Version = "2012-10-17"
    Statement = [
      {
        Effect = "Allow"
        Action = [
          "secretsmanager:GetSecretValue"
        ]
        Resource = [
          aws_secretsmanager_secret.slack_bot_token.arn,
          aws_secretsmanager_secret.slack_app_token.arn
        ]
      }
    ]
  })
}

resource "aws_iam_instance_profile" "slowstrat_profile" {
  name = "slowstrat-instance-profile"
  role = aws_iam_role.slowstrat_ec2_role.name
}

# ── AWS Secrets Manager ────────────────────────────────────────────────────────

resource "aws_secretsmanager_secret" "slack_bot_token" {
  name                    = "slowstrat/slack-bot-token"
  recovery_window_in_days = 7
  # Secrets Manager does not support immediate re-use of this name while the secret is scheduled
  # for deletion. If you see a name conflict after destroy, cancel deletion or delete the secret manually.
}

resource "aws_secretsmanager_secret_version" "slack_bot_token" {
  secret_id     = aws_secretsmanager_secret.slack_bot_token.id
  secret_string = var.slack_bot_token
}

resource "aws_secretsmanager_secret" "slack_app_token" {
  name                    = "slowstrat/slack-app-token"
  recovery_window_in_days = 7
  # Secrets Manager does not support immediate re-use of this name while the secret is scheduled
  # for deletion. If you see a name conflict after destroy, cancel deletion or delete the secret manually.
}

resource "aws_secretsmanager_secret_version" "slack_app_token" {
  secret_id     = aws_secretsmanager_secret.slack_app_token.id
  secret_string = var.slack_app_token
}

# ── Security Group ─────────────────────────────────────────────────────────────

resource "aws_security_group" "slowstrat" {
  name        = "slowstrat-sg"
  description = "Security group for SlowStrat bot"

  # Allow SSH inbound (restrict to your IP in production)
  ingress {
    from_port   = 22
    to_port     = 22
    protocol    = "tcp"
    cidr_blocks = ["0.0.0.0/0"]
  }

  # Allow all outbound (needed for Socket Mode and AWS API calls)
  egress {
    from_port   = 0
    to_port     = 0
    protocol    = "-1"
    cidr_blocks = ["0.0.0.0/0"]
  }

  tags = {
    Name = "slowstrat-sg"
  }
}

# ── Get latest Ubuntu 22.04 AMI ────────────────────────────────────────────────

data "aws_ami" "ubuntu_22_04" {
  most_recent = true
  owners      = ["099720109477"] # Canonical

  filter {
    name   = "name"
    values = ["ubuntu/images/hvm-ssd/ubuntu-jammy-22.04-amd64-server-*"]
  }

  filter {
    name   = "state"
    values = ["available"]
  }
}

# ── EC2 Instance (t3.micro — Free Tier) ───────────────────────────────────────

resource "aws_instance" "slowstrat" {
  ami                         = data.aws_ami.ubuntu_22_04.id
  instance_type               = "t3.micro"
  associate_public_ip_address = true
  iam_instance_profile        = aws_iam_instance_profile.slowstrat_profile.name
  security_groups             = [aws_security_group.slowstrat.name]
  key_name                    = var.key_pair_name

  user_data = base64encode(templatefile("${path.module}/user_data.sh", {
    slack_bot_token_secret_name = aws_secretsmanager_secret.slack_bot_token.name
    slack_app_token_secret_name = aws_secretsmanager_secret.slack_app_token.name
    aws_region                  = var.aws_region
    container_image             = var.container_image
  }))

  metadata_options {
    http_endpoint               = "enabled"
    http_tokens                 = "required"
    http_put_response_hop_limit = 1
  }

  monitoring = true

  tags = {
    Name = "slowstrat-bot"
  }

  depends_on = [
    aws_iam_role_policy.slowstrat_secrets_policy
  ]
}
