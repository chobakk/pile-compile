-- Schema of Alembic revision 0001 (migrations/versions/0001_initial_schema.py, made by alembic upgrade 0001 on an empty SQLite file).
-- Workplace.cs builds a new workplace's DB from it, then Migrate.Upgrade brings it to App.Schema. One statement per ';' at line end.
CREATE TABLE app_setting (
	"key" VARCHAR(100) NOT NULL,
	value JSON,
	CONSTRAINT pk_app_setting PRIMARY KEY ("key")
);

CREATE TABLE audit_log (
	id INTEGER NOT NULL,
	at DATETIME NOT NULL,
	action VARCHAR(30) NOT NULL,
	module VARCHAR(50) NOT NULL,
	record_type VARCHAR(50),
	record_id INTEGER,
	old_value JSON,
	new_value JSON,
	reason TEXT,
	summary TEXT,
	CONSTRAINT pk_audit_log PRIMARY KEY (id)
);

CREATE INDEX ix_audit_log_at ON audit_log (at);

CREATE TABLE backup_history (
	id INTEGER NOT NULL,
	at DATETIME NOT NULL,
	kind VARCHAR(20) NOT NULL,
	file_path TEXT NOT NULL,
	size_bytes INTEGER,
	status VARCHAR(10) NOT NULL,
	message TEXT,
	CONSTRAINT pk_backup_history PRIMARY KEY (id)
);

CREATE TABLE basket_type (
	id INTEGER NOT NULL,
	part INTEGER NOT NULL,
	length_m FLOAT NOT NULL,
	title VARCHAR(100) NOT NULL,
	active BOOLEAN NOT NULL,
	CONSTRAINT pk_basket_type PRIMARY KEY (id),
	CONSTRAINT uq_basket_type_part_length_m UNIQUE (part, length_m)
);

CREATE TABLE contractor (
	id INTEGER NOT NULL,
	name VARCHAR(100) NOT NULL,
	workshop_label VARCHAR(100),
	role VARCHAR(200),
	notes TEXT,
	active BOOLEAN NOT NULL,
	created_at DATETIME NOT NULL,
	updated_at DATETIME NOT NULL,
	CONSTRAINT pk_contractor PRIMARY KEY (id),
	CONSTRAINT uq_contractor_name UNIQUE (name),
	CONSTRAINT uq_contractor_workshop_label UNIQUE (workshop_label)
);

CREATE TABLE import_batch (
	id INTEGER NOT NULL,
	at DATETIME NOT NULL,
	module VARCHAR(50) NOT NULL,
	file_name TEXT NOT NULL,
	file_hash VARCHAR(64) NOT NULL,
	created INTEGER NOT NULL,
	updated INTEGER NOT NULL,
	errors INTEGER NOT NULL,
	CONSTRAINT pk_import_batch PRIMARY KEY (id)
);

CREATE INDEX ix_import_batch_file_hash ON import_batch (file_hash);

CREATE TABLE material_size (
	id INTEGER NOT NULL,
	kind VARCHAR(20) NOT NULL,
	size_mm INTEGER NOT NULL,
	active BOOLEAN NOT NULL,
	CONSTRAINT pk_material_size PRIMARY KEY (id),
	CONSTRAINT uq_material_size_kind_size_mm UNIQUE (kind, size_mm)
);

CREATE TABLE pile_type (
	id INTEGER NOT NULL,
	part INTEGER NOT NULL,
	length_m FLOAT NOT NULL,
	title VARCHAR(100) NOT NULL,
	active BOOLEAN NOT NULL,
	CONSTRAINT pk_pile_type PRIMARY KEY (id),
	CONSTRAINT uq_pile_type_part_length_m UNIQUE (part, length_m)
);

CREATE TABLE daily_report (
	id INTEGER NOT NULL,
	report_date DATE NOT NULL,
	contractor_id INTEGER NOT NULL,
	headcount INTEGER,
	transport_count INTEGER,
	problems TEXT,
	notes TEXT,
	created_at DATETIME NOT NULL,
	updated_at DATETIME NOT NULL,
	CONSTRAINT pk_daily_report PRIMARY KEY (id),
	CONSTRAINT ck_daily_report_headcount_nonneg CHECK (headcount >= 0),
	CONSTRAINT ck_daily_report_transport_nonneg CHECK (transport_count >= 0),
	CONSTRAINT fk_daily_report_contractor_id_contractor FOREIGN KEY(contractor_id) REFERENCES contractor (id),
	CONSTRAINT uq_daily_report_report_date_contractor_id UNIQUE (report_date, contractor_id)
);

CREATE INDEX ix_daily_report_contractor_id ON daily_report (contractor_id);

CREATE INDEX ix_daily_report_report_date ON daily_report (report_date);

CREATE TABLE employee (
	id INTEGER NOT NULL,
	national_id VARCHAR(10) NOT NULL,
	name_key VARCHAR(200) NOT NULL,
	personnel_no VARCHAR(30),
	first_name VARCHAR(100) NOT NULL,
	last_name VARCHAR(100) NOT NULL,
	father_name VARCHAR(100),
	gender VARCHAR(10),
	birth_date DATE,
	birth_place VARCHAR(100),
	job_title VARCHAR(100),
	job_code VARCHAR(20),
	job_code_title VARCHAR(100),
	contractor_id INTEGER,
	mobile VARCHAR(20),
	education VARCHAR(50),
	field_of_study VARCHAR(100),
	marital_status VARCHAR(20),
	children INTEGER,
	address TEXT,
	postal_code VARCHAR(20),
	hire_date DATE,
	termination_date DATE,
	referrer VARCHAR(100),
	card_no VARCHAR(20),
	iban VARCHAR(34),
	insurance_no VARCHAR(20),
	notes TEXT,
	active BOOLEAN NOT NULL,
	extra JSON,
	created_at DATETIME NOT NULL,
	updated_at DATETIME NOT NULL,
	CONSTRAINT pk_employee PRIMARY KEY (id),
	CONSTRAINT fk_employee_contractor_id_contractor FOREIGN KEY(contractor_id) REFERENCES contractor (id)
);

CREATE INDEX ix_employee_contractor_id ON employee (contractor_id);

CREATE INDEX ix_employee_name_key ON employee (name_key);

CREATE UNIQUE INDEX ix_employee_national_id ON employee (national_id);

CREATE TABLE pile (
	id INTEGER NOT NULL,
	pile_number VARCHAR(50),
	pile_type_id INTEGER NOT NULL,
	basket_type_id INTEGER,
	contractor_id INTEGER,
	production_date DATE,
	status VARCHAR(20) NOT NULL,
	rejection_reason TEXT,
	notes TEXT,
	created_at DATETIME NOT NULL,
	updated_at DATETIME NOT NULL,
	CONSTRAINT pk_pile PRIMARY KEY (id),
	CONSTRAINT ck_pile_reject_reason CHECK (status != 'rejected' or rejection_reason is not null),
	CONSTRAINT ck_pile_status_valid CHECK (status in ('pending', 'in_production', 'curing', 'cured', 'mold_opened', 'numbered', 'ready', 'rejected')),
	CONSTRAINT fk_pile_basket_type_id_basket_type FOREIGN KEY(basket_type_id) REFERENCES basket_type (id),
	CONSTRAINT fk_pile_contractor_id_contractor FOREIGN KEY(contractor_id) REFERENCES contractor (id),
	CONSTRAINT fk_pile_pile_type_id_pile_type FOREIGN KEY(pile_type_id) REFERENCES pile_type (id),
	CONSTRAINT uq_pile_pile_number UNIQUE (pile_number)
);

CREATE INDEX ix_pile_production_date ON pile (production_date);

CREATE INDEX ix_pile_status ON pile (status);

CREATE TABLE work_item (
	id INTEGER NOT NULL,
	code VARCHAR(50) NOT NULL,
	title VARCHAR(150) NOT NULL,
	"group" VARCHAR(30) NOT NULL,
	unit VARCHAR(20) NOT NULL,
	per_person BOOLEAN NOT NULL,
	pile_type_id INTEGER,
	basket_type_id INTEGER,
	sort INTEGER NOT NULL,
	active BOOLEAN NOT NULL,
	CONSTRAINT pk_work_item PRIMARY KEY (id),
	CONSTRAINT fk_work_item_basket_type_id_basket_type FOREIGN KEY(basket_type_id) REFERENCES basket_type (id),
	CONSTRAINT fk_work_item_pile_type_id_pile_type FOREIGN KEY(pile_type_id) REFERENCES pile_type (id),
	CONSTRAINT uq_work_item_code UNIQUE (code)
);

CREATE INDEX ix_work_item_group ON work_item ("group");

CREATE TABLE attendance (
	id INTEGER NOT NULL,
	work_date DATE NOT NULL,
	employee_id INTEGER NOT NULL,
	status VARCHAR(10) NOT NULL,
	notes TEXT,
	created_at DATETIME NOT NULL,
	updated_at DATETIME NOT NULL,
	CONSTRAINT pk_attendance PRIMARY KEY (id),
	CONSTRAINT ck_attendance_status_valid CHECK (status in ('present','absent','leave','mission')),
	CONSTRAINT fk_attendance_employee_id_employee FOREIGN KEY(employee_id) REFERENCES employee (id),
	CONSTRAINT uq_attendance_work_date_employee_id UNIQUE (work_date, employee_id)
);

CREATE INDEX ix_attendance_employee_id ON attendance (employee_id);

CREATE INDEX ix_attendance_work_date ON attendance (work_date);

CREATE TABLE curing_record (
	id INTEGER NOT NULL,
	pile_id INTEGER,
	started_at DATETIME NOT NULL,
	steam_target_h FLOAT NOT NULL,
	total_target_h FLOAT NOT NULL,
	steam_ended_at DATETIME,
	total_ended_at DATETIME,
	confirmed BOOLEAN NOT NULL,
	operator VARCHAR(100),
	notes TEXT,
	created_at DATETIME NOT NULL,
	updated_at DATETIME NOT NULL,
	CONSTRAINT pk_curing_record PRIMARY KEY (id),
	CONSTRAINT fk_curing_record_pile_id_pile FOREIGN KEY(pile_id) REFERENCES pile (id)
);

CREATE INDEX ix_curing_record_pile_id ON curing_record (pile_id);

CREATE TABLE daily_report_line (
	id INTEGER NOT NULL,
	report_id INTEGER NOT NULL,
	work_item_id INTEGER NOT NULL,
	quantity FLOAT NOT NULL,
	CONSTRAINT pk_daily_report_line PRIMARY KEY (id),
	CONSTRAINT ck_daily_report_line_qty_nonneg CHECK (quantity >= 0),
	CONSTRAINT fk_daily_report_line_report_id_daily_report FOREIGN KEY(report_id) REFERENCES daily_report (id) ON DELETE CASCADE,
	CONSTRAINT fk_daily_report_line_work_item_id_work_item FOREIGN KEY(work_item_id) REFERENCES work_item (id),
	CONSTRAINT uq_daily_report_line_report_id_work_item_id UNIQUE (report_id, work_item_id)
);

CREATE TABLE payroll_record (
	id INTEGER NOT NULL,
	employee_id INTEGER NOT NULL,
	year INTEGER NOT NULL,
	month INTEGER NOT NULL,
	daily_wage INTEGER,
	contract_days FLOAT,
	attendance_days FLOAT,
	disciplinary_h FLOAT,
	hourly_deduction_h FLOAT,
	incentive_ot_h FLOAT,
	hourly_ot_h FLOAT,
	final_hours FLOAT,
	piecework_amount INTEGER,
	advance INTEGER,
	final_pay INTEGER,
	source VARCHAR(20) NOT NULL,
	notes TEXT,
	created_at DATETIME NOT NULL,
	updated_at DATETIME NOT NULL,
	CONSTRAINT pk_payroll_record PRIMARY KEY (id),
	CONSTRAINT fk_payroll_record_employee_id_employee FOREIGN KEY(employee_id) REFERENCES employee (id),
	CONSTRAINT uq_payroll_record_employee_id_year_month UNIQUE (employee_id, year, month)
);

CREATE INDEX ix_payroll_record_employee_id ON payroll_record (employee_id);

CREATE TABLE piecework_entry (
	id INTEGER NOT NULL,
	work_date DATE NOT NULL,
	employee_id INTEGER NOT NULL,
	work_item_id INTEGER NOT NULL,
	quantity FLOAT NOT NULL,
	notes TEXT,
	created_at DATETIME NOT NULL,
	updated_at DATETIME NOT NULL,
	CONSTRAINT pk_piecework_entry PRIMARY KEY (id),
	CONSTRAINT ck_piecework_entry_qty_nonneg CHECK (quantity >= 0),
	CONSTRAINT fk_piecework_entry_employee_id_employee FOREIGN KEY(employee_id) REFERENCES employee (id),
	CONSTRAINT fk_piecework_entry_work_item_id_work_item FOREIGN KEY(work_item_id) REFERENCES work_item (id),
	CONSTRAINT uq_piecework_entry_work_date_employee_id_work_item_id UNIQUE (work_date, employee_id, work_item_id)
);

CREATE INDEX ix_piecework_entry_employee_id ON piecework_entry (employee_id);

CREATE INDEX ix_piecework_entry_work_date ON piecework_entry (work_date);

CREATE TABLE price (
	id INTEGER NOT NULL,
	work_item_id INTEGER NOT NULL,
	unit_price INTEGER NOT NULL,
	basis VARCHAR(10) NOT NULL,
	effective_from DATE NOT NULL,
	effective_to DATE,
	notes TEXT,
	created_at DATETIME NOT NULL,
	CONSTRAINT pk_price PRIMARY KEY (id),
	CONSTRAINT ck_price_basis_valid CHECK (basis in ('per_piece','per_meter')),
	CONSTRAINT fk_price_work_item_id_work_item FOREIGN KEY(work_item_id) REFERENCES work_item (id)
);

CREATE INDEX ix_price_work_item_id ON price (work_item_id);

CREATE TABLE production_event (
	id INTEGER NOT NULL,
	pile_id INTEGER NOT NULL,
	from_status VARCHAR(20),
	to_status VARCHAR(20) NOT NULL,
	started_at DATETIME,
	completed_at DATETIME,
	operator VARCHAR(100),
	is_override BOOLEAN NOT NULL,
	reason TEXT,
	created_at DATETIME NOT NULL,
	CONSTRAINT pk_production_event PRIMARY KEY (id),
	CONSTRAINT fk_production_event_pile_id_pile FOREIGN KEY(pile_id) REFERENCES pile (id)
);

CREATE INDEX ix_production_event_pile_id ON production_event (pile_id);

CREATE TABLE wage_rate (
	id INTEGER NOT NULL,
	employee_id INTEGER NOT NULL,
	daily_wage INTEGER NOT NULL,
	effective_from DATE NOT NULL,
	effective_to DATE,
	notes TEXT,
	created_at DATETIME NOT NULL,
	CONSTRAINT pk_wage_rate PRIMARY KEY (id),
	CONSTRAINT fk_wage_rate_employee_id_employee FOREIGN KEY(employee_id) REFERENCES employee (id)
);

CREATE INDEX ix_wage_rate_employee_id ON wage_rate (employee_id);

CREATE TABLE alembic_version (
	version_num VARCHAR(32) NOT NULL,
	CONSTRAINT alembic_version_pkc PRIMARY KEY (version_num)
);
