# AWS Free Tier Deployment

This folder contains Terraform infrastructure to deploy SlowStrat to **AWS Free Tier** using a t3.micro EC2 instance.

## AWS Free Tier Details

- **EC2**: t3.micro (1 vCPU, 1 GB RAM)
- **Free allocation**: 750 hours/month (enough for 24/7 usage if under monthly limit)
- **EBS storage**: 30 GB/month (more than enough for k3s + Postgres)
- **Data transfer**: 1 GB/month outbound (covered by Socket Mode + Postgres replication)
- **Secrets Manager**: First 30 days free, then $0.40/secret/month (minimal cost)

## Prerequisites

1. **AWS Account** with Free Tier eligibility (https://aws.amazon.com/free/)
2. **AWS CLI** installed: `pip install awscli` or `brew install awscli`
3. **Terraform** installed: https://developer.hashicorp.com/terraform/install
4. **AWS credentials configured** at `~/.aws/credentials` or via environment variables

   ```bash
   # Configure credentials
   aws configure
   # Enter: Access Key ID, Secret Access Key, default region (us-east-1 recommended)
   ```

5. **EC2 Key Pair** created in AWS Console or CLI:
   ```bash
   aws ec2 create-key-pair --key-name slowstrat-key --query 'KeyMaterial' --output text > ~/.ssh/slowstrat-key.pem
   chmod 600 ~/.ssh/slowstrat-key.pem
   ```

6. **Slack tokens** (Bot token `xoxb-...` and App token `xapp-...`)
   - See [Slack Setup](#slack-setup) below

## Slack Setup

In the [Slack API dashboard](https://api.slack.com/apps):

1. Enable **Socket Mode** → generates `SLACK_APP_TOKEN` (`xapp-...`)
2. Add bot scopes: `chat:write`, `im:write`
3. Subscribe to events: `message.im`, `message.channels`
4. Install to workspace → generates `SLACK_BOT_TOKEN` (`xoxb-...`)

⚠️ **IMPORTANT**: Keep these tokens secret. They are stored in AWS Secrets Manager (not in Terraform state).

## Deploy

1. **Create terraform.tfvars**:
   ```bash
   cp terraform.tfvars.example terraform.tfvars
   ```

2. **Edit terraform.tfvars** and fill in:
   ```hcl
   aws_region = "us-east-1"  # or us-west-1, us-west-2
   slack_bot_token = "xoxb-your-token"
   slack_app_token = "xapp-your-token"
   key_pair_name = "slowstrat-key"  # Name of the EC2 key pair you created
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
   - `instance_public_ip`: Public IP of your EC2 instance
   - `instance_id`: EC2 instance ID

## Monitor Startup

The EC2 instance runs user_data.sh which takes ~2-3 minutes to:
1. Install k3s
2. Fetch Slack tokens from Secrets Manager
3. Launch Postgres StatefulSet
4. Deploy the SlowStrat bot

Watch the startup progress:

```bash
# Replace with your instance public IP
ssh -i ~/.ssh/slowstrat-key.pem ubuntu@<instance_public_ip>

# Inside the instance, check CloudInit logs
tail -f /var/log/cloud-init-output.log

# Check k3s nodes
kubectl get nodes

# Check pods
kubectl get pods

# Check logs for the strategy-game-bot
kubectl logs -f deployment/strategy-game-bot
```

## Accessing the Bot in Slack

Once deployed, send a message in Slack:

```
/order GeneralL move to Prague
```

The bot will respond with messenger travel time and you'll receive DMs as events unfold.

## Cleanup

To avoid unexpected charges:

```bash
terraform destroy
```

This will delete:
- EC2 instance
- Security group
- IAM role and policies
- AWS Secrets Manager secrets

## Cost Estimate

Within Free Tier (first 12 months):
- **EC2 t3.micro**: FREE (750 hours/month)
- **EBS storage**: FREE (30 GB/month)
- **Secrets Manager**: ~$0.40/month (after 30-day free trial)
- **Data transfer**: Mostly FREE (1 GB/month outbound included)

**Total**: ~$0.40/month after trial period (if within free tier limits)

## Troubleshooting

### "Out of Capacity" Error
- AWS occasionally runs out of t3.micro capacity in certain regions
- Try a different region: `aws_region = "us-west-1"` or `"us-west-2"`

### "Invalid key pair" Error
- Ensure the EC2 key pair exists in the region you're deploying to
- Create it with: `aws ec2 create-key-pair --key-name slowstrat-key`

### Instance stuck in "pending"
- Check AWS Console for any error messages
- Verify your AWS account hasn't hit Free Tier limits
- Try`terraform destroy` and redeploy

### Can't SSH to instance
- Verify the key pair file permissions: `chmod 600 ~/.ssh/slowstrat-key.pem`
- Check security group allows SSH from your IP
- Instance may still be initializing (wait 2-3 minutes)

## Regional Recommendations

For Free Tier t3.micro availability:
- **us-east-1** (N. Virginia) — Most capacity
- **us-west-1** (N. California) — Often has capacity
- **us-west-2** (Oregon) — Generally available
- **eu-west-1** (Ireland) — Available in EU

## See Also

- [AWS Free Tier FAQs](https://aws.amazon.com/free/free-tier-faq/)
- [EC2 t3 Instance Types](https://aws.amazon.com/ec2/instance-types/t3/)
- [Terraform AWS Provider](https://registry.terraform.io/providers/hashicorp/aws/latest/docs)
- [k3s Documentation](https://docs.k3s.io/)
