// The local deployment has one voting member. Only bootstrap an unconfigured replica set.
const hello = db.hello();
if (hello.isWritablePrimary && hello.setName === 'heritage') quit(0);
if (!hello.setName && hello.isreplicaset) {
  try {
    db.adminCommand({replSetGetStatus: 1});
  } catch (error) {
    if (error.code !== 94) throw error;
    db.adminCommand({replSetInitiate: {_id: 'heritage', members: [{_id: 0, host: 'mongo:27017'}]}});
  }
}
quit(1);
