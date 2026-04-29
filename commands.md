

cd .\Documents\src\SlowStrat-main\infra-aws\ 
ssh -i .\keys\my-key.pem ubuntu@98.81.24.89


cd ~/Documents/src/github-vincecurran/SlowStrat-repo/infra-aws/
ssh -i ./keys/my-key.pem ubuntu@100.54.147.123


echo "<GITHUB_PAT_TERRAFORM_PACKAGES_2>" | podman login ghcr.io -u terraform-packages-2 --password-stdin 


