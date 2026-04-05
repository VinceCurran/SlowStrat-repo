# OCI Free Tier Deployment

This folder contains Terraform infrastructure to deploy SlowStrat to **Oracle Cloud Free Tier** using an ARM VM.

## OCI Always Free Details

- **Compute**: 2x ARM Compute instances (VM.Standard.A1.Flex, 2 OCPU, 12 GB RAM each)
- **Block Storage**: 200 GB total per month
- **Database**: MySQL HeatWave, PostgreSQL (but we're using on-VM Postgres)
- **Networking**: 10 GB data transfer out per month
- **Vault & KMS**: Encryption at no cost (within limits)
- **No time limit** — stays free as long as you're within usage limits

## Prerequisites

1. **OCI Account** with Always Free tier eligibility
   - Sign up at https://www.oracle.com/cloud/free/
   - Verify your tenancy is in a Free Tier-eligible region

2. **Terraform** installed: https://developer.hashicorp.com/terraform/install

3. **OCI CLI** and credentials configured:
   ```bash
   pip install oci-cli
   oci setup config
   # Enter: tenancy OCID, user OCID, region, key fingerprint, private key path
   ```

   Or manually create `~/.oci/config`:
   ```ini
   [DEFAULT]
   tenancy=ocid1.tenancy.oc1..xxxxx
   user=ocid1.user.oc1..xxxxx
   fingerprint=aa:bb:cc:dd:ee:ff
   key_file=~/.oci/oci_api_key.pem
   region=uk-london-1
   ```

4. **API Key** (private key) generated in OCI Console
   - Profile → My profile → Add API Key → Download private key
   - Save to `~/.oci/oci_api_key.pem`

5. **Slack tokens** (Bot token `xoxb-...` and App token `xapp-...`)
   - See [Slack Setup](#slack-setup) below

## Finding Required Values

In OCI Console:

1. **Tenancy OCID**: Tenant Details page
2. **User OCID**: User Details under your profile
3. **Compartment OCID**: Compartment Details (or use root compartment)
4. **Home Region**: Tenancy Details — used for IAM resources (tags, policies, dynamic groups)
5. **Compute Region**: Choose a Free Tier-eligible region with capacity
   - Try: `uk-london-1`, `us-phoeniux-1`, `us-ashburn-1`

## Slack Setup

In the [Slack API dashboard](https://api.slack.com/apps):

1. Enable **Socket Mode** → generates `SLACK_APP_TOKEN` (`xapp-...`)
2. Add bot scopes: `chat:write`, `im:write`
3. Subscribe to events: `message.im`, `message.channels`
4. Install to workspace → generates `SLACK_BOT_TOKEN` (`xoxb-...`)

⚠️ **IMPORTANT**: Keep these tokens secret. They are stored in OCI Vault (encrypted at rest).

## Deploy

1. **Create terraform.tfvars**:
   ```bash
   cp terraform.tfvars.example terraform.tfvars
   ```

2. **Edit terraform.tfvars** and fill in your OCI credentials:
   ```hcl
   tenancy_ocid    = "ocid1.tenancy.oc1..xxxxx"
   user_ocid       = "ocid1.user.oc1..xxxxx"
   fingerprint     = "aa:bb:cc:dd:ee:ff"
   private_key_path = "~/.oci/oci_api_key.pem"
   compartment_ocid = "ocid1.compartment.oc1..xxxxx"

   region      = "uk-london-1"        # Compute region
   home_region = "uk-london-1"        # Home region (where tenancy was created)

   slack_bot_token  = "xoxb-your-token"
   slack_app_token  = "xapp-your-token"
   ssh_public_key   = "ssh-rsa AAAA... your-key@host"

   container_image = "ghcr.io/yourorg/strategy-game:latest"
   ```

3. **Initialize Terraform**:
   ```bash
   terraform init
   ```

4. **Plan and review**:
   ```bash
   terraform plan
   ```

5. **Apply**:
   ```bash
   terraform apply
   ```

   Terraform will output:
   - `vm_public_ip`: Public IP of your VM
   - `vault_ocid`: OCI Vault OCID

## Monitor Startup

The VM runs user_data.sh which takes ~3-5 minutes to:
1. Install OCI CLI
2. Fetch Slack tokens from OCI Vault (instance principal auth)
3. Install k3s
4. Launch Postgres StatefulSet
5. Deploy the SlowStrat bot

Watch the startup progress:

```bash
# Replace with your VM public IP
ssh ubuntu@<vm_public_ip> tail -f /var/log/cloud-init-output.log

# Once running, connect and check k3s
ssh ubuntu@<vm_public_ip> kubectl get nodes
ssh ubuntu@<vm_public_ip> kubectl get pods
```

## Accessing the Bot in Slack

Once deployed, send a message in Slack:

```
/order GeneralL move to Prague
```

The bot will respond with messenger travel time and you'll receive DMs as events unfold.

## Cleanup

To avoid unexpected charges (and free up free-tier resources):

```bash
terraform destroy
```

This will delete:
- Compute instance
- VCN, subnet, security list
- OCI Vault and secrets
- Dynamic group and IAM policy
- Tags and tag namespaces

## Troubleshooting: Out of Capacity

OCI Free Tier ARM instances have limited capacity. If you see:

```
Error: 500-InternalError, Out of host capacity
```

**Solutions**:

1. **Try a different availability domain**:
   ```bash
   terraform apply -var="availability_domain_index=1"  # or =2
   ```

2. **Try a different region**:
   ```bash
   terraform apply -var="region=us-phoenix-1"  # or uk-london-1, us-ashburn-1
   ```

3. **Wait and retry** — capacity fluctuates throughout the day
   - Try early morning or late evening in your region

4. **Check OCI Console** — might show more details on capacity constraints

ARM instances (`VM.Standard.A1.Flex`) are more constrained than x86. If capacity remains unavailable, consider AWS Free Tier (`infra-aws/`) as an alternative.

## Regional Recommendations

For OCI Always Free capacity:
- **us-phoenix-1** (Arizona) — Generally good capacity
- **uk-london-1** (London) — Often available
- **us-ashburn-1** (Virginia) — Sometimes capacity available

Check OCI documentation for current Always Free regions.

## Cost Estimate

Within Always Free (no time limit, as long as constraints met):
- **VM.Standard.A1.Flex**: FREE (2 OCPU, 12GB RAM)
- **Block Storage (100GB)**: FREE
- **Vault & KMS**: FREE (within limits)
- **Data transfer (10GB/mo)**: FREE

**Total**: $0 (if within usage constraints)

## See Also

- [OCI Always Free Services](https://www.oracle.com/cloud/free/)
- [OCI Free Tier FAQs](https://www.oracle.com/cloud/free/faq/)
- [Terraform OCI Provider](https://registry.terraform.io/providers/oracle/oci/latest/docs)
- [k3s Documentation](https://docs.k3s.io/)
- [AWS Alternative](../infra-aws/) — If OCI capacity is constrained
