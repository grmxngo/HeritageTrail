#!/bin/sh
set -eu

endpoint=http://storage:9000
bucket=heritagetrail
if ! aws --endpoint-url "$endpoint" s3api head-bucket --bucket "$bucket" >/dev/null 2>&1; then
  aws --endpoint-url "$endpoint" s3api create-bucket --bucket "$bucket"
fi
aws --endpoint-url "$endpoint" s3api put-bucket-policy --bucket "$bucket" --policy file:///init/public-images-policy.json

# Refresh the demo files only. Admin uploads live outside catalogue/.
echo "image/webp webp" >> /etc/mime.types
aws --endpoint-url "$endpoint" s3 cp /catalogue/ "s3://$bucket/catalogue/" --recursive --only-show-errors
echo "Media catalogue is ready."
