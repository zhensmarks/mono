import sqlite3, os
db = r"C:\Users\bengs\apptest-bmachine\BMachine\BMachine.db"
print("size:", os.path.getsize(db))
con = sqlite3.connect(db)
cur = con.cursor()
cur.execute("SELECT Key, Value FROM KeyValueStore ORDER BY Key")
for k, v in cur.fetchall():
    print(repr(k), "=>", repr(v)[:80])
con.close()
