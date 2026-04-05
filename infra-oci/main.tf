terraform {
  required_providers {
    oci = {
      source  = "oracle/oci"
      version = "~> 6.0"
    }
  }
}

provider "oci" {
  tenancy_ocid     = var.tenancy_ocid
  user_ocid        = var.user_ocid
  fingerprint      = var.fingerprint
  private_key_path = var.private_key_path
  region           = var.region
}

# IAM resources (dynamic groups, policies, tags) must be created in the home region
provider "oci" {
  alias            = "home"
  tenancy_ocid     = var.tenancy_ocid
  user_ocid        = var.user_ocid
  fingerprint      = var.fingerprint
  private_key_path = var.private_key_path
  region           = var.home_region
}

# ── Tag namespace (used by dynamic group matching rule) ──────────────────────

resource "oci_identity_tag_namespace" "slowstrat" {
  provider       = oci.home
  compartment_id = var.compartment_ocid
  name           = "slowstrat"
  description    = "Tags for SlowStrat resources"
}

resource "oci_identity_tag" "role" {
  provider         = oci.home
  tag_namespace_id = oci_identity_tag_namespace.slowstrat.id
  name             = "role"
  description      = "Role tag for SlowStrat instances"
}

# ── Vault (stores Slack tokens) ──────────────────────────────────────────────

resource "oci_kms_vault" "main" {
  compartment_id = var.compartment_ocid
  display_name   = "slowstrat-vault"
  vault_type     = "DEFAULT"
}

resource "oci_kms_key" "main" {
  compartment_id      = var.compartment_ocid
  display_name        = "slowstrat-key"
  management_endpoint = oci_kms_vault.main.management_endpoint

  key_shape {
    algorithm = "AES"
    length    = 32
  }
}

resource "oci_vault_secret" "slack_bot_token" {
  compartment_id = var.compartment_ocid
  vault_id       = oci_kms_vault.main.id
  key_id         = oci_kms_key.main.id
  secret_name    = "slack-bot-token"

  secret_content {
    content_type = "BASE64"
    content      = base64encode(var.slack_bot_token)
  }
}

resource "oci_vault_secret" "slack_app_token" {
  compartment_id = var.compartment_ocid
  vault_id       = oci_kms_vault.main.id
  key_id         = oci_kms_key.main.id
  secret_name    = "slack-app-token"

  secret_content {
    content_type = "BASE64"
    content      = base64encode(var.slack_app_token)
  }
}

# ── Networking ───────────────────────────────────────────────────────────────

resource "oci_core_vcn" "main" {
  compartment_id = var.compartment_ocid
  display_name   = "slowstrat-vcn"
  cidr_block     = "10.0.0.0/16"
  dns_label      = "slowstrat"
}

resource "oci_core_internet_gateway" "main" {
  compartment_id = var.compartment_ocid
  vcn_id         = oci_core_vcn.main.id
  display_name   = "slowstrat-igw"
  enabled        = true
}

resource "oci_core_route_table" "main" {
  compartment_id = var.compartment_ocid
  vcn_id         = oci_core_vcn.main.id
  display_name   = "slowstrat-rt"

  route_rules {
    destination       = "0.0.0.0/0"
    network_entity_id = oci_core_internet_gateway.main.id
  }
}

resource "oci_core_security_list" "main" {
  compartment_id = var.compartment_ocid
  vcn_id         = oci_core_vcn.main.id
  display_name   = "slowstrat-sl"

  # Allow all outbound (needed for Socket Mode and OCI Vault API calls)
  egress_security_rules {
    destination = "0.0.0.0/0"
    protocol    = "all"
  }

  # SSH inbound (restrict to your IP in production)
  ingress_security_rules {
    protocol = "6" # TCP
    source   = "0.0.0.0/0"

    tcp_options {
      min = 22
      max = 22
    }
  }
}

resource "oci_core_subnet" "main" {
  compartment_id    = var.compartment_ocid
  vcn_id            = oci_core_vcn.main.id
  display_name      = "slowstrat-subnet"
  cidr_block        = "10.0.1.0/24"
  route_table_id    = oci_core_route_table.main.id
  security_list_ids = [oci_core_security_list.main.id]
  dns_label         = "main"
}

# ── Compute (ARM A1 — Always Free) ───────────────────────────────────────────

data "oci_core_images" "ubuntu_arm" {
  compartment_id           = var.compartment_ocid
  operating_system         = "Canonical Ubuntu"
  operating_system_version = "22.04"
  shape                    = "VM.Standard.A1.Flex"
  sort_by                  = "TIMECREATED"
  sort_order               = "DESC"
}

resource "oci_core_instance" "main" {
  compartment_id      = var.compartment_ocid
  display_name        = "slowstrat-vm"
  availability_domain = data.oci_identity_availability_domains.main.availability_domains[var.availability_domain_index].name
  shape               = "VM.Standard.A1.Flex"

  shape_config {
    ocpus         = 2
    memory_in_gbs = 12
  }

  source_details {
    source_type = "image"
    source_id   = data.oci_core_images.ubuntu_arm.images[0].id
  }

  create_vnic_details {
    subnet_id        = oci_core_subnet.main.id
    assign_public_ip = true
  }

  defined_tags = {
    "slowstrat.role" = "bot"
  }

  metadata = {
    ssh_authorized_keys = var.ssh_public_key
    user_data           = base64encode(templatefile("${path.module}/user_data.sh", {
      bot_token_secret_ocid = oci_vault_secret.slack_bot_token.id
      app_token_secret_ocid = oci_vault_secret.slack_app_token.id
      container_image       = var.container_image
      region                = var.region
    }))
  }

  # Ensure IAM policy exists before the instance boots and runs user_data.sh
  depends_on = [
    oci_identity_policy.slowstrat_vault_read,
    oci_identity_tag.role,
  ]
}

data "oci_identity_availability_domains" "main" {
  compartment_id = var.tenancy_ocid
}

# ── IAM: Dynamic Group + Policy (allows the VM to read Vault secrets) ─────────

resource "oci_identity_dynamic_group" "slowstrat_vm" {
  provider       = oci.home
  compartment_id = var.tenancy_ocid
  name           = "slowstrat-vm-group"
  description    = "Dynamic group for the SlowStrat VM instance"

  # Matches all instances in the compartment tagged with the slowstrat tag
  matching_rule = "All {instance.compartment.id = '${var.compartment_ocid}', tag.slowstrat.role.value = 'bot'}"
}

resource "oci_identity_policy" "slowstrat_vault_read" {
  provider       = oci.home
  compartment_id = var.compartment_ocid
  name           = "slowstrat-vault-read"
  description    = "Allows the SlowStrat VM to read secrets from the Vault"

  statements = [
    "Allow dynamic-group ${oci_identity_dynamic_group.slowstrat_vm.name} to read secret-bundles in compartment id ${var.compartment_ocid} where target.vault.id = '${oci_kms_vault.main.id}'",
    "Allow dynamic-group ${oci_identity_dynamic_group.slowstrat_vm.name} to use keys in compartment id ${var.compartment_ocid} where target.key.id = '${oci_kms_key.main.id}'",
  ]
}
