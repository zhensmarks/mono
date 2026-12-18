import sqlite3, json
db = r"C:\Users\bengs\apptest-bmachine\BMachine\BMachine.db"
rows = {
 "Trello.EditingBoardId": "667ecc96bee30015e838b669",
 "Trello.EditingListId": "68180ea016681efa4f5063c5",
 "Trello.RevisionBoardId": "66824a6ef3b4b4adc1829361",
 "Trello.RevisionListId": "67c2cb2932536924392ff73b",
 "Trello.LateBoardId": "66f3a96002a948357e031025",
 "Trello.LateListId": "67aea8b5ffdd1eec21be5d78",
 "Trello.AccBoardId": "667ecc96bee30015e838b669",
 "Trello.AccListId": "69aa2e04344af434f2b4f10b",
 "Trello.QcBoardId": "66824500f8ac2f77e199d3e1",
 "Trello.IsConnected": "True",
}
con = sqlite3.connect(db)
cur = con.cursor()
for k, v in rows.items():
    cur.execute("INSERT OR REPLACE INTO KeyValueStore (Key, Value, Type, UpdatedAt) VALUES (?, ?, 'System.String', datetime('now'))", (k, json.dumps(v)))
print("seeded:", len(rows))
con.commit()
cur.execute("SELECT Key FROM KeyValueStore WHERE Key LIKE 'Trello.%'")
print("trello rows now:", [r[0] for r in cur.fetchall()])
con.close()
