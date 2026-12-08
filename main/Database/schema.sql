DROP TABLE IF EXISTS payments, loans, copies, book_genres, book_authors,
                     books, genres, authors, clients, accounts
CASCADE;

-- BookRow schema (PostgreSQL).

CREATE TABLE authors (
    author_id   SERIAL PRIMARY KEY,
    author_code VARCHAR(20) UNIQUE NOT NULL,
    first_name  VARCHAR(80) NOT NULL,
    last_name   VARCHAR(80) NOT NULL
);

CREATE TABLE books (
    book_id        SERIAL PRIMARY KEY,
    book_code      VARCHAR(20) UNIQUE NOT NULL,
    title          VARCHAR(200) NOT NULL,
    subtitle       VARCHAR(200),
    publisher      VARCHAR(120),
    published_year INT,
    edition        VARCHAR(40),
    language       VARCHAR(40)
);

CREATE TABLE genres (
    genre_id   SERIAL PRIMARY KEY,
    genre_code VARCHAR(20) UNIQUE NOT NULL,
    genre_name VARCHAR(80) NOT NULL
);

-- name/first_name/last_name removed from book_authors: they are derivable from authors (avoids duplicated data)
CREATE TABLE book_authors (
    book_author_id SERIAL PRIMARY KEY,
    book_code      VARCHAR(20) NOT NULL REFERENCES books(book_code) ON DELETE CASCADE,
    author_code    VARCHAR(20) NOT NULL REFERENCES authors(author_code),
    UNIQUE (book_code, author_code)
);

CREATE TABLE book_genres (
    book_genre_id SERIAL PRIMARY KEY,
    book_code     VARCHAR(20) NOT NULL REFERENCES books(book_code) ON DELETE CASCADE,
    genre_code    VARCHAR(20) NOT NULL REFERENCES genres(genre_code),
    UNIQUE (book_code, genre_code)
);

-- Added: barcode. The librarian scans a physical COPY, not the abstract book.
CREATE TABLE copies (
    copy_id        SERIAL PRIMARY KEY,
    barcode        VARCHAR(40) UNIQUE NOT NULL,
    book_code      VARCHAR(20) NOT NULL REFERENCES books(book_code) ON DELETE CASCADE,
    condition      VARCHAR(30) DEFAULT 'good',
    shelf_location VARCHAR(40),
    status         VARCHAR(20) NOT NULL DEFAULT 'available'
                   CHECK (status IN ('available','borrowed','lost','damaged'))
);

CREATE TABLE clients (
    client_id       SERIAL PRIMARY KEY,
    client_code     VARCHAR(20) UNIQUE NOT NULL,
    first_name      VARCHAR(80) NOT NULL,
    last_name       VARCHAR(80) NOT NULL,
    status          VARCHAR(20) NOT NULL DEFAULT 'active' CHECK (status IN ('active','expired','suspended')),
    date_subscribed DATE NOT NULL DEFAULT CURRENT_DATE,
    gender          VARCHAR(20),
    contact_number  VARCHAR(30),
    email           VARCHAR(120),
    expiration_date DATE NOT NULL,
    birthdate       DATE,
    client_type     VARCHAR(20) NOT NULL DEFAULT 'regular'
                    CHECK (client_type IN ('regular','student','pwd'))
);

CREATE TABLE accounts (
    account_id    SERIAL PRIMARY KEY,
    username      VARCHAR(50) UNIQUE NOT NULL,
    password_hash VARCHAR(200) NOT NULL,   -- store a hash (BCrypt), never the plain password
    role          VARCHAR(20) NOT NULL CHECK (role IN ('admin','librarian'))
);

-- Changes vs ERD: loans point to copy_id (not book_code) so a specific copy is tracked;
-- account_id = the librarian who processed it; added date_returned; overdue_date -> due_date.
CREATE TABLE loans (
    loan_id        SERIAL PRIMARY KEY,
    copy_id        INT NOT NULL REFERENCES copies(copy_id),
    client_code    VARCHAR(20) NOT NULL REFERENCES clients(client_code),
    account_id     INT NOT NULL REFERENCES accounts(account_id),
    date_borrowed  DATE NOT NULL DEFAULT CURRENT_DATE,
    due_date       DATE NOT NULL,
    date_returned  DATE,
    status         VARCHAR(20) NOT NULL DEFAULT 'active' CHECK (status IN ('active','returned','overdue')),
    initial_total_amount NUMERIC(10,2) NOT NULL DEFAULT 0
);

-- Only one active loan per copy
CREATE UNIQUE INDEX ux_loans_one_active_per_copy ON loans(copy_id) WHERE date_returned IS NULL;

-- Payments now only hold payment data; names/subscription fields already live in clients.
CREATE TABLE payments (
    payment_id      SERIAL PRIMARY KEY,
    loan_id         INT REFERENCES loans(loan_id),    -- NULL for a registration/renewal payment
    client_code     VARCHAR(20) REFERENCES clients(client_code),  -- set for a registration/renewal payment
    payment_type    VARCHAR(20) NOT NULL DEFAULT 'loan' CHECK (payment_type IN ('loan','registration','renewal')),
    account_id      INT REFERENCES accounts(account_id),
    payment_amount  NUMERIC(10,2) NOT NULL,          -- pending: the fine; once paid: the total collected
    status          VARCHAR(20) NOT NULL DEFAULT 'pending' CHECK (status IN ('pending','paid')),
    date_created    DATE NOT NULL DEFAULT CURRENT_DATE,
    date_paid       DATE,
    fine_amount     NUMERIC(10,2),                   -- the original fine, before discount and VAT
	borrow_fee      NUMERIC(10,2) NOT NULL DEFAULT 0, -- for registration/renewal rows, the fee net of VAT
    discount_type   VARCHAR(40),                     -- e.g. 'Senior Citizen', NULL if none
    discount_rate   NUMERIC(5,2)  NOT NULL DEFAULT 0,   -- percent, e.g. 20.00
    discount_amount NUMERIC(10,2) NOT NULL DEFAULT 0,
    vat_rate        NUMERIC(5,2)  NOT NULL DEFAULT 0,   -- percent, e.g. 12.00
    vat_amount      NUMERIC(10,2) NOT NULL DEFAULT 0,
    total_paid      NUMERIC(10,2),                   -- fine - discount + VAT
    amount_tendered NUMERIC(10,2),                   -- cash received (equals total_paid for GCash/Card)
    change_given    NUMERIC(10,2),
    payment_method  VARCHAR(20),                     -- Cash, GCash or Card
    payment_reference VARCHAR(20),                   -- GCash number, or last 4 digits of the card
    card_brand      VARCHAR(20),                     -- Visa or Mastercard
    CHECK ((payment_type = 'loan' AND loan_id IS NOT NULL)
           OR (payment_type IN ('registration','renewal') AND client_code IS NOT NULL))
);

CREATE INDEX ix_payments_client ON payments (client_code);

CREATE INDEX ix_books_title ON books (lower(title));
CREATE INDEX ix_copies_book ON copies (book_code);
CREATE INDEX ix_loans_client ON loans (client_code);

-- Sample data for testing
INSERT INTO accounts (username, password_hash, role) VALUES ('librarian1', 'CHANGE_ME_HASH', 'librarian'), ('admin', 'CHANGE_ME_HASH', 'admin');
INSERT INTO authors (author_code, first_name, last_name) VALUES ('A001','Jose','Rizal'), ('A002','Robert','Martin');
INSERT INTO genres (genre_code, genre_name) VALUES ('G001','Fiction'), ('G002','Technology');
INSERT INTO books (book_code, title, publisher, published_year, edition, language) VALUES
  ('B001','Noli Me Tangere','Berlin Press',1887,'1st','Filipino'),
  ('B002','Clean Code','Prentice Hall',2008,'1st','English');
INSERT INTO book_authors (book_code, author_code) VALUES ('B001','A001'), ('B002','A002');
INSERT INTO book_genres (book_code, genre_code) VALUES ('B001','G001'), ('B002','G002');
INSERT INTO copies (barcode, book_code, shelf_location) VALUES ('1000001','B001','A-1'), ('1000002','B001','A-1'), ('1000003','B002','B-2');
INSERT INTO clients (client_code, first_name, last_name, expiration_date) VALUES ('C0001','Juan','Dela Cruz', CURRENT_DATE + INTERVAL '1 year');