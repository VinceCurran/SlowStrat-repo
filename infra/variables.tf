variable "tenancy_ocid" {
  description = "OCI tenancy OCID"
  type        = string
}

variable "user_ocid" {
  description = "OCI user OCID"
  type        = string
}

variable "fingerprint" {
  description = "OCI API key fingerprint"
  type        = string
}

variable "private_key_path" {
  description = "Path to OCI API private key"
  type        = string
  default     = "~/.oci/oci_api_key.pem"
}

variable "region" {
  description = "OCI region (must support Always Free A1)"
  type        = string
  default     = "uk-london-1"
}

variable "compartment_ocid" {
  description = "OCI compartment OCID"
  type        = string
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

variable "ssh_public_key" {
  description = "SSH public key for VM access"
  type        = string
}

variable "container_image" {
  description = "Docker image for the strategy game bot"
  type        = string
  default     = "ghcr.io/yourorg/strategy-game:latest"
}
