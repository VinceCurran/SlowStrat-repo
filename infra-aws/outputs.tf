output "instance_public_ip" {
  description = "Public IP of the EC2 instance — use for SSH access"
  value       = aws_instance.slowstrat.public_ip
}

output "instance_id" {
  description = "EC2 instance ID"
  value       = aws_instance.slowstrat.id
}

output "slack_bot_secret_arn" {
  description = "ARN of the Slack bot token secret"
  value       = aws_secretsmanager_secret.slack_bot_token.arn
}

output "slack_app_secret_arn" {
  description = "ARN of the Slack app token secret"
  value       = aws_secretsmanager_secret.slack_app_token.arn
}
