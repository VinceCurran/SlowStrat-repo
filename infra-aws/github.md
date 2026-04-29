

terraform-packages


podman login ghcr.io -u VinceCurran

echo <GITHUB_PAT_VINCECURRAN> | docker login ghcr.io -u VinceCurran --password-stdin

echo <GITHUB_PAT_VINCECURRAN> | podman login ghcr.io -u VinceCurran --password-stdin

echo <GITHUB_PAT_TERRAFORM_PACKAGES_2> | podman login ghcr.io -u terraform-packages-2 --password-stdin
