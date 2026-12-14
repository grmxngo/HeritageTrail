#!/bin/sh
set -eu

AWS_SECRET_ACCESS_KEY=$(cat /run/storage/secret)
export AWS_SECRET_ACCESS_KEY

endpoint=http://storage:9000
bucket=heritagetrail
if ! aws --endpoint-url "$endpoint" s3api head-bucket --bucket "$bucket" >/dev/null 2>&1; then
  aws --endpoint-url "$endpoint" s3api create-bucket --bucket "$bucket"
fi
aws --endpoint-url "$endpoint" s3api put-bucket-policy --bucket "$bucket" --policy file:///init/public-images-policy.json
echo "Public image bucket is ready."
