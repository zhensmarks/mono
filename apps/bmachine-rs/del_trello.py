import sqlite3
db = r"C:\Users\bengs\apptest-bmachine\BMachine\BMachine.db"
con = sqlite3.connect(db)
cur = con.cursor()
cur.execute("DELETE FROM KeyValueStore WHERE Key IN ('Trello.ApiKey','Trello.Token')")
print("deleted:", cur.rowcount)
con.commit()
cur.execute("SELECT Key FROM KeyValueStore WHERE Key LIKE 'Trello.%'")
print("remaining:", cur.fetchall())
con.close()
