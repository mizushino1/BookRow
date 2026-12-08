--------------------------SEEDS-------------------------
-- =====================================================================
-- BookRow seed data
-- Run after schema.sql (or after migration_client_fees.sql on an older DB),
-- in the bookrow database:
--   psql -U postgres -d bookrow -f seed.sql
--
-- Login after running:
--   librarian1 / librarian123
--   admin      / admin123
--   (change these later — see AuthService.HashPassword for generating new ones)
-- =====================================================================

-- ---------------------------------------------------------------------
-- Clear existing sample rows (safe to re-run; respects FK order)
-- ---------------------------------------------------------------------
TRUNCATE TABLE payments, loans, copies, book_genres, book_authors,
               books, genres, authors, clients RESTART IDENTITY CASCADE;

-- Accounts are NOT truncated (don't want to wipe real staff logins by accident).
-- If this is a fresh database, accounts may not exist yet — insert them first:
INSERT INTO accounts (username, password_hash, role)
VALUES
  ('librarian1', 'CHANGE_ME_HASH', 'librarian'),
  ('admin',      'CHANGE_ME_HASH', 'admin')
ON CONFLICT (username) DO NOTHING;

-- Set the real, working password hashes
UPDATE accounts SET password_hash = 'pbkdf2$100000$4+FDJJsSzf6Hi1cfZWyAUg==$QpkoERFdHdSR3iiZQK/9nXZqDD0UsrDkIAw2e1lz2Fw=' WHERE username = 'librarian1';
UPDATE accounts SET password_hash = 'pbkdf2$100000$Gk1N5Pg8UHprxqK22QohiQ==$A4CrBCCQrHAH0X2U8WKuSWRtGkEC96HwrCT1EsaAg8M=' WHERE username = 'admin';

-- ---------------------------------------------------------------------
-- Genres (modern library top-level categories)
-- ---------------------------------------------------------------------
INSERT INTO genres (genre_code, genre_name) VALUES
  ('G001','Fiction'),
  ('G002','Technology'),
  ('G003','Non-Fiction'),
  ('G004','Mystery & Thriller'),
  ('G005','Science Fiction'),
  ('G006','Fantasy'),
  ('G007','Romance'),
  ('G008','Horror'),
  ('G009','Historical Fiction'),
  ('G010','Biography & Memoir'),
  ('G011','Poetry'),
  ('G012','Drama & Plays'),
  ('G013','Classic Literature'),
  ('G014','Young Adult'),
  ('G015','Children''s Books'),
  ('G016','Graphic Novels & Comics'),
  ('G017','History'),
  ('G018','Philosophy'),
  ('G019','Religion & Spirituality'),
  ('G020','Psychology'),
  ('G021','Self-Help'),
  ('G022','Business & Economics'),
  ('G023','Politics & Government'),
  ('G024','Law'),
  ('G025','Education'),
  ('G026','Science'),
  ('G027','Mathematics'),
  ('G028','Medicine & Health'),
  ('G029','Engineering'),
  ('G030','Computer Science'),
  ('G031','Environmental Studies'),
  ('G032','Travel'),
  ('G033','Cooking & Food'),
  ('G034','Art & Photography'),
  ('G035','Music'),
  ('G036','Sports & Recreation'),
  ('G037','True Crime'),
  ('G038','Reference'),
  ('G039','Language & Linguistics'),
  ('G040','Social Sciences');

-- ---------------------------------------------------------------------
-- Authors
-- ---------------------------------------------------------------------
INSERT INTO authors (author_code, first_name, last_name) VALUES
  ('A001','Jose','Rizal'),
  ('A002','Robert','Martin'),
  ('A003','George','Orwell'),
  ('A004','Jane','Austen'),
  ('A005','J.R.R.','Tolkien'),
  ('A006','Agatha','Christie'),
  ('A007','Isaac','Asimov'),
  ('A008','Yuval Noah','Harari'),
  ('A009','Michelle','Obama'),
  ('A010','Stephen','King'),
  ('A011','Haruki','Murakami'),
  ('A012','Paulo','Coelho'),
  ('A013','Malcolm','Gladwell'),
  ('A014','Andy','Weir'),
  ('A015','Chimamanda Ngozi','Adichie');

-- ---------------------------------------------------------------------
-- Books
-- ---------------------------------------------------------------------
INSERT INTO books (book_code, title, subtitle, publisher, published_year, edition, language) VALUES
  ('B001','Noli Me Tangere', NULL, 'Berlin Press', 1887, '1st', 'Filipino'),
  ('B002','Clean Code', 'A Handbook of Agile Software Craftsmanship', 'Prentice Hall', 2008, '1st', 'English'),
  ('B003','1984', NULL, 'Secker & Warburg', 1949, '1st', 'English'),
  ('B004','Pride and Prejudice', NULL, 'T. Egerton', 1813, '1st', 'English'),
  ('B005','The Hobbit', NULL, 'George Allen & Unwin', 1937, '1st', 'English'),
  ('B006','Murder on the Orient Express', NULL, 'Collins Crime Club', 1934, '1st', 'English'),
  ('B007','Foundation', NULL, 'Gnome Press', 1951, '1st', 'English'),
  ('B008','Sapiens', 'A Brief History of Humankind', 'Harvill Secker', 2011, '1st', 'English'),
  ('B009','Becoming', NULL, 'Crown Publishing', 2018, '1st', 'English'),
  ('B010','The Shining', NULL, 'Doubleday', 1977, '1st', 'English'),
  ('B011','Norwegian Wood', NULL, 'Kodansha', 1987, '1st', 'Japanese'),
  ('B012','The Alchemist', NULL, 'HarperTorch', 1988, '1st', 'Portuguese'),
  ('B013','Outliers', 'The Story of Success', 'Little, Brown and Company', 2008, '1st', 'English'),
  ('B014','Project Hail Mary', NULL, 'Ballantine Books', 2021, '1st', 'English'),
  ('B015','Half of a Yellow Sun', NULL, 'Fourth Estate', 2006, '1st', 'English');

-- ---------------------------------------------------------------------
-- Book <-> Author
-- ---------------------------------------------------------------------
INSERT INTO book_authors (book_code, author_code) VALUES
  ('B001','A001'),
  ('B002','A002'),
  ('B003','A003'),
  ('B004','A004'),
  ('B005','A005'),
  ('B006','A006'),
  ('B007','A007'),
  ('B008','A008'),
  ('B009','A009'),
  ('B010','A010'),
  ('B011','A011'),
  ('B012','A012'),
  ('B013','A013'),
  ('B014','A014'),
  ('B015','A015');

-- ---------------------------------------------------------------------
-- Book <-> Genre
-- ---------------------------------------------------------------------
INSERT INTO book_genres (book_code, genre_code) VALUES
  ('B001','G001'), ('B001','G009'), ('B001','G013'),
  ('B002','G002'), ('B002','G030'),
  ('B003','G001'), ('B003','G005'), ('B003','G013'),
  ('B004','G001'), ('B004','G007'), ('B004','G013'),
  ('B005','G001'), ('B005','G006'),
  ('B006','G001'), ('B006','G004'),
  ('B007','G001'), ('B007','G005'),
  ('B008','G003'), ('B008','G017'), ('B008','G040'),
  ('B009','G003'), ('B009','G010'),
  ('B010','G001'), ('B010','G008'),
  ('B011','G001'), ('B011','G013'),
  ('B012','G001'), ('B012','G021'),
  ('B013','G003'), ('B013','G020'), ('B013','G022'),
  ('B014','G001'), ('B014','G005'),
  ('B015','G001'), ('B015','G009');

-- ---------------------------------------------------------------------
-- Copies (physical items; each has its own barcode)
-- ---------------------------------------------------------------------
INSERT INTO copies (barcode, book_code, shelf_location, status) VALUES
  ('1000001','B001','A-1','available'),
  ('1000002','B001','A-1','available'),
  ('1000003','B002','B-2','available'),
  ('1000004','B002','B-2','borrowed'),
  ('1000005','B003','A-2','available'),
  ('1000006','B003','A-2','available'),
  ('1000007','B004','A-3','available'),
  ('1000008','B005','C-1','available'),
  ('1000009','B005','C-1','borrowed'),
  ('1000010','B006','A-4','available'),
  ('1000011','B007','C-2','available'),
  ('1000012','B008','D-1','available'),
  ('1000013','B008','D-1','available'),
  ('1000014','B009','D-2','available'),
  ('1000015','B010','A-5','available'),
  ('1000016','B011','A-6','available'),
  ('1000017','B012','E-1','available'),
  ('1000018','B013','D-3','available'),
  ('1000019','B014','C-3','available'),
  ('1000020','B015','A-7','available');

-- ---------------------------------------------------------------------
-- Clients (sample borrowers — mix of active/expired/suspended)
-- ---------------------------------------------------------------------
INSERT INTO clients (client_code, first_name, last_name, status, gender, contact_number, email, date_subscribed, expiration_date, birthdate, client_type) VALUES
  ('C0001','Juan','Dela Cruz','active','Male','09171234567','juan.delacruz@example.com', CURRENT_DATE - INTERVAL '2 months', CURRENT_DATE + INTERVAL '10 months', DATE '1958-03-14', 'regular'),
  ('C0002','Maria','Santos','active','Female','09281234567','maria.santos@example.com', CURRENT_DATE - INTERVAL '1 month', CURRENT_DATE + INTERVAL '11 months', DATE '2004-06-20', 'student'),
  ('C0003','Pedro','Reyes','expired',NULL,'09391234567', NULL, CURRENT_DATE - INTERVAL '14 months', CURRENT_DATE - INTERVAL '2 months', DATE '1985-01-10', 'regular'),
  ('C0004','Ana','Lim','active','Female','09451234567','ana.lim@example.com', CURRENT_DATE - INTERVAL '3 months', CURRENT_DATE + INTERVAL '9 months', DATE '1990-09-02', 'pwd'),
  ('C0005','Mark','Tan','suspended','Male',NULL,'mark.tan@example.com', CURRENT_DATE - INTERVAL '6 months', CURRENT_DATE + INTERVAL '6 months', DATE '1999-12-01', 'regular');

-- ---------------------------------------------------------------------
-- Sample loans (to make Circulation / fines logic testable)
-- One overdue + unreturned (for fine calc), one returned on time
-- ---------------------------------------------------------------------
INSERT INTO loans (copy_id, client_code, account_id, date_borrowed, due_date, date_returned, status, initial_total_amount)
SELECT c.copy_id, 'C0001', a.account_id, CURRENT_DATE - INTERVAL '12 days', CURRENT_DATE - INTERVAL '5 days', NULL, 'active', 0
FROM copies c, accounts a
WHERE c.barcode = '1000004' AND a.username = 'librarian1';

INSERT INTO loans (copy_id, client_code, account_id, date_borrowed, due_date, date_returned, status, initial_total_amount)
SELECT c.copy_id, 'C0002', a.account_id, CURRENT_DATE - INTERVAL '10 days', CURRENT_DATE - INTERVAL '3 days', NULL, 'active', 0
FROM copies c, accounts a
WHERE c.barcode = '1000009' AND a.username = 'librarian1';

-- ---------------------------------------------------------------------
-- Sample registration / renewal payments
-- Flat ₱50 fee, VAT-inclusive, never discounted (see PaymentCalc.ComputeInclusive):
--   net = 50 / 1.12 = 44.64,  vat = 50 - 44.64 = 5.36,  total = 50.00
-- loan_id is NULL here on purpose — these payments are not tied to any loan.
-- ---------------------------------------------------------------------
INSERT INTO payments (loan_id, client_code, payment_type, account_id, payment_amount, status,
                       date_created, date_paid, fine_amount, borrow_fee, discount_type, discount_rate,
                       discount_amount, vat_rate, vat_amount, total_paid, amount_tendered, change_given, payment_method)
SELECT NULL, 'C0001', 'registration', a.account_id, 50.00, 'paid',
       CURRENT_DATE - INTERVAL '2 months', CURRENT_DATE - INTERVAL '2 months', 0, 44.64, NULL, 0,
       0, 12.00, 5.36, 50.00, 50.00, 0.00, 'Cash'
FROM accounts a WHERE a.username = 'librarian1';

INSERT INTO payments (loan_id, client_code, payment_type, account_id, payment_amount, status,
                       date_created, date_paid, fine_amount, borrow_fee, discount_type, discount_rate,
                       discount_amount, vat_rate, vat_amount, total_paid, amount_tendered, change_given, payment_method)
SELECT NULL, 'C0002', 'registration', a.account_id, 50.00, 'paid',
       CURRENT_DATE - INTERVAL '1 month', CURRENT_DATE - INTERVAL '1 month', 0, 44.64, NULL, 0,
       0, 12.00, 5.36, 50.00, 100.00, 50.00, 'Cash'
FROM accounts a WHERE a.username = 'librarian1';

INSERT INTO payments (loan_id, client_code, payment_type, account_id, payment_amount, status,
                       date_created, date_paid, fine_amount, borrow_fee, discount_type, discount_rate,
                       discount_amount, vat_rate, vat_amount, total_paid, amount_tendered, change_given, payment_method)
SELECT NULL, 'C0003', 'renewal', a.account_id, 50.00, 'paid',
       CURRENT_DATE - INTERVAL '14 months', CURRENT_DATE - INTERVAL '14 months', 0, 44.64, NULL, 0,
       0, 12.00, 5.36, 50.00, 50.00, 0.00, 'GCash'
FROM accounts a WHERE a.username = 'admin';

-- =====================================================================
-- Done. Verify with:
--   SELECT COUNT(*) FROM books;    SELECT COUNT(*) FROM copies;
--   SELECT COUNT(*) FROM clients;  SELECT COUNT(*) FROM genres;
--   SELECT payment_type, client_code, loan_id, total_paid FROM payments;
-- =====================================================================