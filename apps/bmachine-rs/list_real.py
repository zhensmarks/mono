import sqlite3, os
real = r"C:\Users\bengs\AppData\Roaming\BMachine\BMachine.db"
print("real exists:", os.path.exists(real), "size:", os.path.getsize(real) if os.path.exists(real) else "-")
con = sqlite3.connect("file:" + real + "?mode=ro", uri=True)
cur = con.cursor()
cur.execute("SELECT Key, Value FROM KeyValueStore ORDER BY Key")
rows = cur.fetchall()
print("real total keys:", len(rows))
for k, v in rows:
    if "rello" in k or "oogle" in k or "ocalOutput" in k or "criptsPath" in k:
        print(repr(k), "=>", repr(v)[:100])
con.close()
