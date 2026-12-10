data "aws_subnet" "default" {
  availability_zone = var.availability_zone
  default_for_az    = true
}

data "aws_ami" "slowroad" {
  most_recent = true
  owners      = ["self"]

  filter {
    name   = "name"
    values = ["slowroad-base-*"]
  }
}

data "aws_iam_policy_document" "backup_writer" {
  statement {
    actions   = ["s3:PutObject", "s3:GetObject"]
    resources = ["arn:aws:s3:::${var.backup_bucket}/postgres/*"]
  }

  statement {
    actions   = ["s3:GetObject"]
    resources = ["arn:aws:s3:::${var.backup_bucket}/deploy/*"]
  }
}

resource "aws_iam_policy" "backup_writer" {
  name   = "slowroad-backup-writer"
  policy = data.aws_iam_policy_document.backup_writer.json
}

module "ec2_instance" {
  source  = "terraform-aws-modules/ec2-instance/aws"
  version = "6.4.1"

  name               = var.instance_name
  instance_type      = var.instance_type
  key_name           = var.key_name
  subnet_id          = data.aws_subnet.default.id
  ami                = data.aws_ami.slowroad.id
  ignore_ami_changes = true
  create_eip         = true

  create_iam_instance_profile = true
  iam_role_name               = "slowroad-ec2"
  iam_role_use_name_prefix    = false

  iam_role_policies = {
    backups = aws_iam_policy.backup_writer.arn
    ssm     = "arn:aws:iam::aws:policy/AmazonSSMManagedInstanceCore"
  }

  # No SSH ingress: CI and admins reach the box through SSM, which connects outbound.
  security_group_ingress_rules = {
    http  = { from_port = 80, to_port = 80, cidr_ipv4 = "0.0.0.0/0" }
    https = { from_port = 443, to_port = 443, cidr_ipv4 = "0.0.0.0/0" }
  }

  tags = {
    Project = var.project
    Env     = var.environment
  }
}

resource "aws_ebs_volume" "pgdata" {
  availability_zone = var.availability_zone
  size              = 5
  type              = "gp3"
  encrypted         = true
  final_snapshot    = true

  tags = {
    Name    = "slowroad-pgdata"
    Project = var.project
  }

  lifecycle {
    prevent_destroy = true
  }
}

resource "aws_volume_attachment" "pgdata" {
  device_name = "/dev/sdf"
  instance_id = module.ec2_instance.id
  volume_id   = aws_ebs_volume.pgdata.id
}

resource "aws_ssm_parameter" "ec2_instance_id" {
  name  = "/slowroad/dev/ec2_instance_id"
  type  = "String"
  value = module.ec2_instance.id
}

resource "aws_ssm_parameter" "ec2_host" {
  name  = "/slowroad/dev/ec2_host"
  type  = "String"
  value = module.ec2_instance.public_ip
}

# Postgres only reads the password on first init, so it must never change.
resource "random_password" "db" {
  length  = 32
  special = false

  lifecycle {
    prevent_destroy = true
  }
}

resource "aws_ssm_parameter" "db_password" {
  name  = "/slowroad/dev/postgres_password"
  type  = "SecureString"
  value = random_password.db.result
}

output "public_ip" {
  value = module.ec2_instance.public_ip
}
