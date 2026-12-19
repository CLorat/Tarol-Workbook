# The test site's VM on Hetzner Cloud (deploy/README.md; as Tarol Atlas's): one server, a firewall, the admin's SSH key.
# cloud-init installs Docker and the deploy user; GitHub Actions deploys over SSH (.github/workflows/deploy.yml).
#
#   export HCLOUD_TOKEN=<project token, Read & Write>   # never in a file in git
#   tofu init && tofu apply -var admin_ssh_public_key="$(cat ~/.ssh/id_ed25519.pub)" \
#                           -var deploy_ssh_public_key="$(cat workbook-deploy.pub)"
#
# State is local (terraform.tfstate, ignored by git): one person, one VM. It holds no secret but the server's details.

terraform {
  required_version = ">= 1.8"
  required_providers {
    hcloud = {
      source  = "hetznercloud/hcloud"
      version = "~> 1.52"
    }
  }
}

provider "hcloud" {} # reads HCLOUD_TOKEN

variable "name" {
  description = "Name of the server, firewall and key."
  type        = string
  default     = "workbook-staging"
}

variable "server_type" {
  description = "Hetzner server type: cx23 (2 vCPU, 4 GB) is plenty for Workbook, PostgreSQL and Caddy."
  type        = string
  default     = "cx23"
}

variable "location" {
  description = "Hetzner location: nbg1, fsn1 or hel1."
  type        = string
  default     = "nbg1"
}

variable "admin_ssh_public_key" {
  description = "Your own public key: root login for maintenance (not used by the deploy)."
  type        = string
}

variable "deploy_ssh_public_key" {
  description = "Public half of the deploy key whose private half is the GitHub secret STAGING_SSH_KEY."
  type        = string
}

variable "ssh_source_ips" {
  description = "Addresses allowed to reach SSH. GitHub's hosted runners have no fixed addresses, so the default is open; keys only, no passwords."
  type        = list(string)
  default     = ["0.0.0.0/0", "::/0"]
}

resource "hcloud_ssh_key" "admin" {
  name       = "${var.name}-admin"
  public_key = var.admin_ssh_public_key
}

resource "hcloud_firewall" "this" {
  name = var.name
  rule {
    description = "SSH"
    direction   = "in"
    protocol    = "tcp"
    port        = "22"
    source_ips  = var.ssh_source_ips
  }
  rule {
    description = "HTTP (ACME challenge, redirect to HTTPS)"
    direction   = "in"
    protocol    = "tcp"
    port        = "80"
    source_ips  = ["0.0.0.0/0", "::/0"]
  }
  rule {
    description = "HTTPS"
    direction   = "in"
    protocol    = "tcp"
    port        = "443"
    source_ips  = ["0.0.0.0/0", "::/0"]
  }
  rule {
    description = "HTTP/3"
    direction   = "in"
    protocol    = "udp"
    port        = "443"
    source_ips  = ["0.0.0.0/0", "::/0"]
  }
}

resource "hcloud_server" "this" {
  name         = var.name
  server_type  = var.server_type
  location     = var.location
  image        = "ubuntu-24.04"
  ssh_keys     = [hcloud_ssh_key.admin.id]
  firewall_ids = [hcloud_firewall.this.id]
  user_data    = templatefile("${path.module}/cloud-init.yaml", { deploy_ssh_public_key = var.deploy_ssh_public_key })
  public_net {
    ipv4_enabled = true
    ipv6_enabled = true
  }
  lifecycle {
    # cloud-init runs once; changing it later must not replace the server (and lose its certificates) by surprise
    ignore_changes = [user_data]
  }
}

output "ipv4" {
  description = "For the DNS record check.lorat.eu (A) and the secret STAGING_HOST."
  value       = hcloud_server.this.ipv4_address
}

output "ipv6" {
  description = "For AAAA records (optional)."
  value       = hcloud_server.this.ipv6_address
}
