---
category: fixed
audience: users, operators
area: metadata
action: none
breaking: false
---

Adding or refreshing an author no longer fails when Hardcover or Goodreads returns an edition with no usable title or identity. Invalid editions are skipped and counted in the log while valid books and both audiobook/ebook copies are retained. Missing work titles are recovered from valid editions, and completely untitled works no longer abort or pollute the author's catalog. This fixes the Stephen King author and book additions reported in SeerrNG #744 and ChaptarrNG #263.
