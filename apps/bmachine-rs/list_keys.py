import sqlite3
db = r"C:\Users\bengs\apptest-bmachine\BMachine\BMachine.db"
con = sqlite3.connect(db)
cur = con.cursor()
cur.execute("SELECT name FROM sqlite_master WHERE type='table'")
print("tables:", cur.fetchall())
cur.execute("SELECT Key FROM KeyValueStore")
keys = [r[0] for r in cur.fetchall()]
print("total keys:", len(keys))
print("trello keys:", [k for k in keys if "rello" in k or "oard" in k or "ist" in k])
con.close()
