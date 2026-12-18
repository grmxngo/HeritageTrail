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

# Only this prefix belongs to the initial collection. Staff uploads use separate keys.
revision=c33e872131018cf8f4fe219837b76d1bd8ae92c2
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
cd "$work"
aws --endpoint-url "$endpoint" s3api list-objects-v2 --bucket "$bucket" --prefix catalogue/ > existing.json
python3 /init/catalogue.py "$revision"
if [ -d files ]; then
  echo "image/webp webp" >> /etc/mime.types
  aws --endpoint-url "$endpoint" s3 cp files/ "s3://$bucket/catalogue/" --recursive --only-show-errors
  echo "$revision" | aws --endpoint-url "$endpoint" s3 cp - "s3://$bucket/catalogue/$revision.ready" --only-show-errors
fi
echo "Media catalogue is ready."
