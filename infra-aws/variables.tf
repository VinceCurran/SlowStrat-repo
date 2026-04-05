variable "aws_region" {
  description = "AWS region for deployment (use us-east-1 or us-west-1 for Free Tier availability)"
  type        = string
  default     = "us-east-1"
}

variable "slack_bot_token" {
  description = "Slack bot token (xoxb-...)"
  type        = string
  sensitive   = true
}

variable "slack_app_token" {
  description = "Slack app-level token (xapp-...)"
  type        = string
  sensitive   = true
}

variable "key_pair_name" {
  description = "AWS EC2 key pair name for SSH access (must already exist in your AWS account)"
  type        = string
}

variable "container_image" {
  description = "Docker image for the strategy game bot"
  type        = string
  default     = "ghcr.io/yourorg/strategy-game:latest"
}
