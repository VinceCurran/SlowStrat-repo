output "vm_public_ip" {
  description = "Public IP of the VM — use for SSH access"
  value       = oci_core_instance.main.public_ip
}

output "vault_ocid" {
  description = "OCI Vault OCID"
  value       = oci_kms_vault.main.id
}
